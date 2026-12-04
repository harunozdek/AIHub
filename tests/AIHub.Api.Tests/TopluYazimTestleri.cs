using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using AIHub.Api.Tests.Altyapi;
using AIHub.Application.Abstractions;
using AIHub.Domain.Logs;
using AIHub.Infrastructure.Persistence;
using AIHub.Infrastructure.Queue;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace AIHub.Api.Tests;

// Spec 0021 — partili yazım: parti sınırı ve tek işlem (AC-1), bekleme sınırı (AC-2), partideki bozuk kayıt (AC-3),
// geçici depo hatası (AC-4). Testler kendi kuyruklarını kullanır.
[Trait("Category", "Integration")]
[Collection(IngestionCollection.Name)]
public sealed class TopluYazimTestleri(ContainerFixture containers)
{
    private static readonly TimeSpan Kisa = TimeSpan.FromSeconds(15);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string YeniKuyruk() => "aihub.logs.test-" + Guid.NewGuid().ToString("N")[..8];

    private static QueuedLogEntry Girdi(string servis, string mesaj) =>
        new(Guid.CreateVersion7(), servis, "Info", mesaj, null, null, null, null, DateTimeOffset.UtcNow);

    private static (byte[] Govde, string? MessageId) Mesaj(QueuedLogEntry girdi) =>
        (JsonSerializer.SerializeToUtf8Bytes(girdi), girdi.Id.ToString());

    [Fact]
    public async Task AC1_Bekleyen_450_log_en_az_uc_partide_her_parti_tek_islemde_yazilir()
    {
        var servis = TestVerisi.YeniServisAdi();
        var kuyruk = YeniKuyruk();
        var girdiler = Enumerable.Range(0, 450).Select(i => Girdi(servis, $"parti-{i}")).ToArray();
        await TestVerisi.KuyrugaTopluYayinlaAsync(containers, girdiler.Select(Mesaj), kuyruk);

        await using var factory = new AIHubFactory(containers) { QueueName = kuyruk };
        _ = factory.CreateClient();

        Assert.True(await TestVerisi.BekleAsync(async () => (await TestVerisi.KayitlariOkuAsync(containers, servis)).Count == 450, Kisa),
            $"450 kayıt yazılmadı. {await TestVerisi.KuyrukDurumuAsync(containers, kuyruk)}");
        await Task.Delay(500, Ct);
        var kayitlar = await TestVerisi.KayitlariOkuAsync(containers, servis);
        Assert.Equal(girdiler.Select(g => g.Id).Order(), kayitlar.Select(k => k.Id).Order());

        // Aynı işlemde yazılan satırlar aynı xmin'i taşır: her grup bir partidir.
        var partiler = await IslemBoyutlariAsync(servis);
        Assert.True(partiler.Count >= 3, $"Parti sayısı {partiler.Count}: [{string.Join(", ", partiler)}]");
        Assert.All(partiler, boyut => Assert.InRange(boyut, 1, 200));
        Assert.True(partiler.Count(b => b > 1) >= 2, $"Kayıtlar partiler hâlinde yazılmadı: [{string.Join(", ", partiler)}]");
    }

    [Fact]
    public async Task AC2_Sakin_anda_tek_log_1_sn_icinde_yazilir()
    {
        var servis = TestVerisi.YeniServisAdi();
        await using var factory = new AIHubFactory(containers) { QueueName = YeniKuyruk() };
        var client = await factory.AnahtarliIstemciAsync(containers, servis);
        // Tüketici bağlansın: ilk gönderimin ölçümüne bağlantı kurma süresi girmesin.
        Assert.Equal(HttpStatusCode.Accepted, (await client.GonderAsync(new { level = "Info", message = "isinma" })).StatusCode);
        Assert.True(await TestVerisi.BekleAsync(async () => (await TestVerisi.KayitlariOkuAsync(containers, servis)).Count == 1, Kisa));

        var sure = Stopwatch.StartNew();
        Assert.Equal(HttpStatusCode.Accepted, (await client.GonderAsync(new { level = "Info", message = "tek" })).StatusCode);
        var yazildi = await TestVerisi.BekleAsync(
            async () => (await TestVerisi.KayitlariOkuAsync(containers, servis)).Any(k => k.Message == "tek"), TimeSpan.FromSeconds(1));
        sure.Stop();

        Assert.True(yazildi, $"Tek log 1 sn içinde yazılmadı ({sure.ElapsedMilliseconds} ms).");
    }

    [Fact]
    public async Task AC3_Partideki_bozuk_kayit_ve_okunamayan_mesaj_olu_kuyruga_gecerliler_yazilir()
    {
        var servis = TestVerisi.YeniServisAdi();
        var kuyruk = YeniKuyruk();
        var kayitlar = new BellekLogSaglayici();
        var gecerliler = Enumerable.Range(0, 10).Select(i => Girdi(servis, $"gecerli-{i}")).ToArray();
        var zehirli = new QueuedLogEntry(Guid.CreateVersion7(), servis, "Error", "a\0b", null, null, null, null, DateTimeOffset.UtcNow);
        var okunamayanKimlik = Guid.CreateVersion7().ToString();
        // Bozuk kayıtlar partinin ortasında: hepsi aynı partiye düşer.
        await TestVerisi.KuyrugaTopluYayinlaAsync(containers,
            [.. gecerliler[..5].Select(Mesaj), Mesaj(zehirli), (Encoding.UTF8.GetBytes("{bozuk"), okunamayanKimlik), .. gecerliler[5..].Select(Mesaj)],
            kuyruk);

        await using var temel = new AIHubFactory(containers)
        {
            QueueName = kuyruk,
            TestServices = s => s.AddSingleton<ILoggerProvider>(kayitlar),
        };
        await using var factory = temel.WithWebHostBuilder(b => b.ConfigureLogging(l => l.AddFilter<BellekLogSaglayici>(null, Microsoft.Extensions.Logging.LogLevel.Trace)));
        _ = factory.CreateClient();

        Assert.True(await TestVerisi.BekleAsync(async () => (await TestVerisi.KayitlariOkuAsync(containers, servis)).Count == 10, Kisa),
            "Partinin geçerli logları yazılmadı.");
        await Task.Delay(500, Ct);
        Assert.Equal(gecerliler.Select(g => g.Id).Order(), (await TestVerisi.KayitlariOkuAsync(containers, servis)).Select(k => k.Id).Order());
        var olu = await TestVerisi.KuyrukIcerigiAsync(containers, kuyruk + ".dead");
        Assert.Equal(2, olu.Count);
        Assert.Contains(olu, m => m.MessageId == zehirli.Id.ToString() && m.Sebep == "depo reddetti");
        Assert.Contains(olu, m => m.MessageId == okunamayanKimlik && m.Sebep == "çözülemedi");
        Assert.Empty(await TestVerisi.KuyrukIcerigiAsync(containers, kuyruk));
        Assert.Contains(kayitlar.Satirlar, s => s.StartsWith("Error ", StringComparison.Ordinal) && s.Contains(zehirli.Id.ToString(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task AC4_Parti_yazilirken_veritabani_hata_verirse_parti_kaybolmaz_birer_kez_yazilir()
    {
        var servis = TestVerisi.YeniServisAdi();
        var kuyruk = YeniKuyruk();
        var girdiler = Enumerable.Range(0, 5).Select(i => Girdi(servis, $"gecici-{i}")).ToArray();
        await TestVerisi.KuyrugaTopluYayinlaAsync(containers, girdiler.Select(Mesaj), kuyruk);
        var depo = new GeciciHataliDepoSayaci(kalanHata: 2);

        await using var factory = new AIHubFactory(containers)
        {
            QueueName = kuyruk,
            TestServices = s => s.AddScoped<ILogEntryRepository>(sp =>
                new GeciciHataliDepo(ActivatorUtilities.CreateInstance<LogEntryRepository>(sp), depo)),
        };
        _ = factory.CreateClient();

        Assert.True(await TestVerisi.BekleAsync(async () => (await TestVerisi.KayitlariOkuAsync(containers, servis)).Count == 5, Kisa),
            "Geçici hatadan sonra parti yazılmadı.");
        await Task.Delay(500, Ct);
        Assert.Equal(girdiler.Select(g => g.Id).Order(), (await TestVerisi.KayitlariOkuAsync(containers, servis)).Select(k => k.Id).Order());
        Assert.True(depo.BasarisizDeneme >= 2, $"Geçici hata üretilmedi ({depo.BasarisizDeneme}).");
        Assert.Empty(await TestVerisi.KuyrukIcerigiAsync(containers, kuyruk + ".dead"));
        Assert.Empty(await TestVerisi.KuyrukIcerigiAsync(containers, kuyruk));
    }

    /// <summary>
    /// Review 1, F-2: parti depo hatası yüzünden elde tutulurken okunamayan mesaj ölü kuyruğa henüz gitmez. Ancak parti
    /// yazılınca, ack'ten hemen önce gider; oturum bu arada kırılsaydı ölü kuyruğa ikinci kez düşerdi.
    /// </summary>
    [Fact]
    public async Task Olu_mesaj_parti_yazilmadan_once_yayinlanmaz()
    {
        var servis = TestVerisi.YeniServisAdi();
        var kuyruk = YeniKuyruk();
        var gecerli = Girdi(servis, "gecerli");
        var okunamayanKimlik = Guid.CreateVersion7().ToString();
        await TestVerisi.KuyrugaTopluYayinlaAsync(containers, [(Encoding.UTF8.GetBytes("{bozuk"), okunamayanKimlik), Mesaj(gecerli)], kuyruk);
        var depo = new GeciciHataliDepoSayaci(kalanHata: 6);

        await using var factory = new AIHubFactory(containers)
        {
            QueueName = kuyruk,
            TestServices = s => s.AddScoped<ILogEntryRepository>(sp =>
                new GeciciHataliDepo(ActivatorUtilities.CreateInstance<LogEntryRepository>(sp), depo)),
        };
        _ = factory.CreateClient();

        Assert.True(await TestVerisi.BekleAsync(() => Task.FromResult(depo.BasarisizDeneme >= 2), Kisa), "Geçici hata üretilmedi.");
        Assert.Empty(await TestVerisi.KuyrukIcerigiAsync(containers, kuyruk + ".dead"));

        Assert.True(await TestVerisi.BekleAsync(async () => (await TestVerisi.KayitlariOkuAsync(containers, servis)).Count == 1, Kisa));
        Assert.True(await TestVerisi.BekleAsync(async () => (await TestVerisi.KuyrukIcerigiAsync(containers, kuyruk + ".dead")).Count == 1, Kisa));
        Assert.Equal(okunamayanKimlik, Assert.Single(await TestVerisi.KuyrukIcerigiAsync(containers, kuyruk + ".dead")).MessageId);
    }

    private async Task<IReadOnlyList<long>> IslemBoyutlariAsync(string servis)
    {
        await using var ds = NpgsqlDataSource.Create(containers.Postgres.GetConnectionString());
        await using var cmd = ds.CreateCommand("SELECT count(*) FROM log_entries WHERE service_name = $1 GROUP BY xmin::text");
        cmd.Parameters.AddWithValue(servis);
        await using var reader = await cmd.ExecuteReaderAsync(Ct);
        var boyutlar = new List<long>();
        while (await reader.ReadAsync(Ct))
        {
            boyutlar.Add(reader.GetInt64(0));
        }

        return boyutlar;
    }
}

/// <summary>Testler arası paylaşılan sayaç: depo scoped olduğu için her parti yeni bir örnek alır.</summary>
internal sealed class GeciciHataliDepoSayaci(int kalanHata)
{
    private int _kalan = kalanHata;
    private int _basarisiz;

    public int BasarisizDeneme => Volatile.Read(ref _basarisiz);

    public bool HataVer()
    {
        if (Interlocked.Decrement(ref _kalan) < 0)
        {
            return false;
        }

        Interlocked.Increment(ref _basarisiz);
        return true;
    }
}

/// <summary>Toplu yazımın ilk birkaç denemesinde geçici hata verir (bağlantı kopması gibi), sonra gerçek depoya geçer.</summary>
internal sealed class GeciciHataliDepo(ILogEntryRepository gercek, GeciciHataliDepoSayaci sayac) : ILogEntryRepository
{
    public Task AddIfAbsentAsync(LogEntry entry, CancellationToken cancellationToken) => gercek.AddIfAbsentAsync(entry, cancellationToken);

    public Task AddRangeIfAbsentAsync(IReadOnlyList<LogEntry> entries, CancellationToken cancellationToken) =>
        sayac.HataVer()
            ? throw new TimeoutException("Test: geçici depo hatası.")
            : gercek.AddRangeIfAbsentAsync(entries, cancellationToken);
}
