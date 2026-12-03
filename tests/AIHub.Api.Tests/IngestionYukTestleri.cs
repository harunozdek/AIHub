using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AIHub.Api.Tests.Altyapi;
using Npgsql;

namespace AIHub.Api.Tests;

// Kendi container'ları olan ayrı bir koleksiyon; DisableParallelization: ölçüme paralel testlerin yükü girmez.
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class IngestionYukCollection : ICollectionFixture<ContainerFixture>
{
    public const string Name = "IngestionYuk";
}

// Spec 0021, AC-8 (C-3) — 10 sn boyunca saniyede 1.000 log: hepsi kabul edilir, kabul süresinin p95'i 200 ms altında,
// son gönderimden sonra 10 sn içinde 10.000'inin hepsi veritabanında ve her biri tek kayıt. Varsayılan parti ve sınır
// ayarlarıyla (200 log / 250 ms / 1.000.000) çalışır.
[Trait("Category", "Integration")]
[Collection(IngestionYukCollection.Name)]
public sealed class IngestionYukTestleri(ContainerFixture containers)
{
    private const int Hiz = 1_000;
    private static readonly TimeSpan Sure = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan P95Esigi = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan YazimEsigi = TimeSpan.FromSeconds(10);

    /// <summary>Gönderici bu hızın altında kalırsa ölçüm geçersizdir (plan 0021, risk 6): makine yükü, AIHub değil.</summary>
    private const double EnDusukGonderimHizi = Hiz * 0.95;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AC8_10_sn_boyunca_saniyede_1000_log_kabul_edilir_ve_10_sn_icinde_yazilir()
    {
        var servis = TestVerisi.YeniServisAdi();
        await using var factory = new AIHubFactory(containers) { QueueName = "aihub.logs.yuk-" + Guid.NewGuid().ToString("N")[..8] };
        var client = await factory.AnahtarliIstemciAsync(containers, servis);
        // Isınma: bağlantılar, kanallar ve JIT ölçüme girmesin.
        for (var i = 0; i < 20; i++)
        {
            Assert.Equal(HttpStatusCode.Accepted, (await client.GonderAsync(new { level = "Info", message = $"isinma-{i}" })).StatusCode);
        }

        Assert.True(await TestVerisi.BekleAsync(async () => await KayitSayisiAsync(servis) == 20, TimeSpan.FromSeconds(10)));

        var toplam = (int)(Hiz * Sure.TotalSeconds);
        var sureler = new ConcurrentBag<double>();
        var kabulEdilenler = new ConcurrentBag<Guid>();
        var digerDurumlar = new ConcurrentBag<HttpStatusCode>();
        var gonderimBaslangiclari = new long[toplam];
        var saat = Stopwatch.StartNew();

        // Açık döngülü zamanlama: i. gönderim başlangıçtan i ms sonra planlanır; yanıtı beklemek sonraki gönderimi
        // geciktirmez. Yavaşlayan bir AIHub böylece kendi yükünü azaltamaz.
        var gorevler = Enumerable.Range(0, toplam).Select(async i =>
        {
            var plan = TimeSpan.FromMilliseconds(i * 1000.0 / Hiz);
            var kalan = plan - saat.Elapsed;
            if (kalan > TimeSpan.Zero)
            {
                await Task.Delay(kalan, Ct);
            }

            gonderimBaslangiclari[i] = saat.ElapsedTicks;
            var tek = Stopwatch.StartNew();
            var yanit = await client.GonderAsync(new { level = "Info", message = $"yuk-{i}" });
            tek.Stop();
            sureler.Add(tek.Elapsed.TotalMilliseconds);
            if (yanit.StatusCode == HttpStatusCode.Accepted)
            {
                kabulEdilenler.Add((await yanit.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid());
            }
            else
            {
                digerDurumlar.Add(yanit.StatusCode);
            }
        }).ToArray();
        await Task.WhenAll(gorevler);
        var sonYanit = saat.Elapsed;

        var gonderimSuresi = TimeSpan.FromTicks((long)((gonderimBaslangiclari.Max() - gonderimBaslangiclari.Min()) * (TimeSpan.TicksPerSecond / (double)Stopwatch.Frequency)));
        var gonderimHizi = toplam / Math.Max(gonderimSuresi.TotalSeconds, 0.001);
        var sirali = sureler.Order().ToArray();
        var p95 = TimeSpan.FromMilliseconds(sirali[(int)Math.Ceiling(sirali.Length * 0.95) - 1]);

        var yazim = Stopwatch.StartNew();
        var hepsiYazildi = await TestVerisi.BekleAsync(async () => await KayitSayisiAsync(servis) == toplam + 20, YazimEsigi);
        yazim.Stop();

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"yük: {toplam} gönderim, gönderim hızı {gonderimHizi:F0}/sn, kabul p95 {p95.TotalMilliseconds:F0} ms, " +
            $"p50 {sirali[sirali.Length / 2]:F0} ms, en uzun {sirali[^1]:F0} ms, son yanıt {sonYanit.TotalSeconds:F1} sn, " +
            $"son yanıttan tümü DB'de: {(hepsiYazildi ? $"{yazim.Elapsed.TotalSeconds:F1} sn" : "süre doldu")}");

        Assert.True(gonderimHizi >= EnDusukGonderimHizi,
            $"Ölçüm geçersiz: gönderici yalnızca {gonderimHizi:F0}/sn'ye ulaşabildi (hedef {Hiz}/sn). Makine yükü olabilir (R-03).");
        Assert.True(digerDurumlar.IsEmpty, $"{digerDurumlar.Count} gönderim kabul edilmedi: {string.Join(", ", digerDurumlar.Distinct())}");
        Assert.Equal(toplam, kabulEdilenler.Count);
        Assert.True(p95 < P95Esigi, $"Kabul süresinin p95'i {p95.TotalMilliseconds:F0} ms (eşik {P95Esigi.TotalMilliseconds} ms).");
        Assert.True(hepsiYazildi, $"Son yanıttan sonra {YazimEsigi.TotalSeconds} sn içinde {toplam} logun hepsi yazılmadı ({await KayitSayisiAsync(servis) - 20} yazıldı).");

        // Her kabul edilen log tam olarak bir kez yazıldı.
        var yazilanlar = await KimliklerAsync(servis);
        Assert.Equal(yazilanlar.Count, yazilanlar.Distinct().Count());
        Assert.Subset(yazilanlar.ToHashSet(), kabulEdilenler.ToHashSet());
    }

    private async Task<long> KayitSayisiAsync(string servis)
    {
        await using var ds = NpgsqlDataSource.Create(containers.Postgres.GetConnectionString());
        await using var cmd = ds.CreateCommand("SELECT count(*) FROM log_entries WHERE service_name = $1");
        cmd.Parameters.AddWithValue(servis);
        return (long)(await cmd.ExecuteScalarAsync(Ct))!;
    }

    private async Task<IReadOnlyList<Guid>> KimliklerAsync(string servis)
    {
        await using var ds = NpgsqlDataSource.Create(containers.Postgres.GetConnectionString());
        await using var cmd = ds.CreateCommand("SELECT id FROM log_entries WHERE service_name = $1");
        cmd.Parameters.AddWithValue(servis);
        await using var reader = await cmd.ExecuteReaderAsync(Ct);
        var kimlikler = new List<Guid>();
        while (await reader.ReadAsync(Ct))
        {
            kimlikler.Add(reader.GetGuid(0));
        }

        return kimlikler;
    }
}
