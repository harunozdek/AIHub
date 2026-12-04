using System.Net;
using AIHub.Api.Tests.Altyapi;
using AIHub.Application.Abstractions;
using AIHub.Domain.Logs;
using Microsoft.Extensions.DependencyInjection;

namespace AIHub.Api.Tests;

// Spec 0001 — AC-9 (kayıpsızlık) ve AC-10 (kuyruk / anahtar deposu erişilemez); Spec 0020 — AC-3, AC-4 (RabbitMQ).
// Kayıpsızlık testleri kendi kuyruklarını kullanır: paylaşılan kuyruktaki başka testlerin mesajları sayımları bozmaz.
[Trait("Category", "Integration")]
[Collection(IngestionCollection.Name)]
public sealed class DayaniklilikTestleri(ContainerFixture containers)
{
    private static readonly TimeSpan Uzun = TimeSpan.FromSeconds(60);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string YeniKuyruk() => "aihub.logs.test-" + Guid.NewGuid().ToString("N")[..8];

    /// <summary>
    /// Spec 0021 (AC-4, AC-5; review 1, F-1): kayıpsızlık iki parti düzeniyle sınanır. "varsayilan": bütün mesajlar
    /// aynı çok kayıtlı partiye düşer (parti içi). "kucuk": her mesaj ayrı partidir (parti sınırları).
    /// </summary>
    private static IReadOnlyDictionary<string, string?> Parti(string duzen) => duzen switch
    {
        "varsayilan" => new Dictionary<string, string?>(),
        "kucuk" => new Dictionary<string, string?> { ["Ingestion:BatchSize"] = "1", ["Ingestion:PrefetchCount"] = "4" },
        _ => throw new ArgumentOutOfRangeException(nameof(duzen)),
    };

    [Theory]
    [InlineData("varsayilan")]
    [InlineData("kucuk")]
    public async Task AC3_Veritabani_erisilemezken_kabul_edilenler_geri_gelince_birer_kez_yazilir(string partiDuzeni)
    {
        var servis = TestVerisi.YeniServisAdi();
        var kuyruk = YeniKuyruk();

        // 1) Depo ayaktayken kabul: tüketici kapalı, kayıtlar kuyrukta bekler.
        await using (var kabul = new AIHubFactory(containers) { ConsumerEnabled = false, QueueName = kuyruk })
        {
            var client = await kabul.AnahtarliIstemciAsync(containers, servis);
            for (var i = 0; i < 3; i++)
            {
                Assert.Equal(HttpStatusCode.Accepted, (await client.GonderAsync(new { level = "Error", message = $"kayit-{i}" })).StatusCode);
            }
        }

        // 2) Depo gerçekten erişilemez olur; tüketici mesajları alır ama yazamaz, onaylamadan elde tutar.
        // Dondurulmuş container'ın port eşlemesi okunamaz: bağlantı dizesi önceden alınır.
        var postgres = containers.Postgres.GetConnectionString();
        await containers.Postgres.PauseAsync(Ct);
        var tuketici = new AIHubFactory(containers) { MigrateOnStartup = false, PostgresConnectionOverride = postgres, QueueName = kuyruk, Settings = Parti(partiDuzeni) };
        try
        {
            _ = tuketici.CreateClient();
            Assert.True(
                await TestVerisi.BekleAsync(async () => await TestVerisi.KuyrukSayilariAsync(containers, kuyruk) is (0, 1), Uzun),
                $"Tüketici, depo erişilemezken mesajları elde tutmadı. {await TestVerisi.KuyrukDurumuAsync(containers, kuyruk)}");
        }
        finally
        {
            // 3) Depo geri gelir.
            await containers.Postgres.UnpauseAsync(Ct);
        }

        try
        {
            Assert.True(
                await TestVerisi.BekleAsync(async () => (await TestVerisi.KayitlariOkuAsync(containers, servis)).Count == 3, Uzun),
                "Depo geri geldikten sonra kabul edilmiş kayıtlar yazılmadı.");
            await Task.Delay(500, Ct);
            var kayitlar = await TestVerisi.KayitlariOkuAsync(containers, servis);
            Assert.Equal(["kayit-0", "kayit-1", "kayit-2"], kayitlar.Select(k => k.Message).Order());
            Assert.Equal(3, kayitlar.Select(k => k.Id).Distinct().Count());
            Assert.Empty(await TestVerisi.KuyrukIcerigiAsync(containers, kuyruk + ".dead"));
        }
        finally
        {
            await tuketici.DisposeAsync();
        }

        Assert.Empty(await TestVerisi.KuyrukIcerigiAsync(containers, kuyruk));
    }

    [Theory]
    [InlineData("varsayilan")]
    [InlineData("kucuk")]
    public async Task AC4_Backend_kayitlari_islemeden_yeniden_baslarsa_kuyruktaki_loglar_kaybolmaz(string partiDuzeni)
    {
        var servis = TestVerisi.YeniServisAdi();
        var kuyruk = YeniKuyruk();

        // 0) Mesajlar tüketici yokken kabul edilir: yeniden başlayacak süreç ikisini birlikte alır (review 2, F-2).
        await using (var kabul = new AIHubFactory(containers) { ConsumerEnabled = false, QueueName = kuyruk })
        {
            var client = await kabul.AnahtarliIstemciAsync(containers, servis);
            Assert.Equal(HttpStatusCode.Accepted, (await client.GonderAsync(new { level = "Critical", message = "a" })).StatusCode);
            Assert.Equal(HttpStatusCode.Accepted, (await client.GonderAsync(new { level = "Critical", message = "b" })).StatusCode);
        }

        // 1) Mesajları alıp yazamadan (depo yazımı hep başarısız) kapanan süreç.
        var partiler = new BasarisizPartiKaydi();
        await using (var ilk = new AIHubFactory(containers)
        {
            QueueName = kuyruk,
            Settings = Parti(partiDuzeni),
            TestServices = s => s.AddScoped<ILogEntryRepository>(_ => new HepBasarisizDepo(partiler)),
        })
        {
            _ = ilk.CreateClient();
            // Önkoşul: iki mesaj da tüketiciye teslim edildi (kuyrukta hazır mesaj yok), en az bir yazım denendi ve
            // hiçbiri onaylanmadı.
            Assert.True(
                await TestVerisi.BekleAsync(async () => await TestVerisi.KuyrukSayilariAsync(containers, kuyruk) is (0, 1) && partiler.EnBuyuk > 0, Uzun),
                $"Önkoşul sağlanmadı. {await TestVerisi.KuyrukDurumuAsync(containers, kuyruk)}");
        }

        // Kapsam (review 1/2, F-1/F-2): varsayılan düzende iki mesaj aynı çok kayıtlı partideydi, küçük düzende ayrı.
        Assert.Equal(partiDuzeni == "varsayilan" ? 2 : 1, partiler.EnBuyuk);

        Assert.Empty(await TestVerisi.KayitlariOkuAsync(containers, servis));

        // 2) Süreç kapanınca onaylanmamış mesajlar aracıda kuyruğa döner; yeniden başlayan süreç ikisini de yazar.
        Assert.Equal(2, (await TestVerisi.KuyrukIcerigiAsync(containers, kuyruk)).Count);
        await using var ikinci = new AIHubFactory(containers) { QueueName = kuyruk, Settings = Parti(partiDuzeni) };
        _ = ikinci.CreateClient();

        Assert.True(await TestVerisi.BekleAsync(async () => (await TestVerisi.KayitlariOkuAsync(containers, servis)).Count == 2, Uzun));
        await Task.Delay(500, Ct);
        Assert.Equal(["a", "b"], (await TestVerisi.KayitlariOkuAsync(containers, servis)).Select(k => k.Message).Order());
    }

    [Fact]
    public async Task AC4_RabbitMQ_yeniden_baslarsa_kuyruktaki_loglar_kaybolmaz()
    {
        var servis = TestVerisi.YeniServisAdi();
        var kuyruk = YeniKuyruk();

        await using (var kabul = new AIHubFactory(containers) { ConsumerEnabled = false, QueueName = kuyruk })
        {
            var client = await kabul.AnahtarliIstemciAsync(containers, servis);
            Assert.Equal(HttpStatusCode.Accepted, (await client.GonderAsync(new { level = "Error", message = "x" })).StatusCode);
            Assert.Equal(HttpStatusCode.Accepted, (await client.GonderAsync(new { level = "Error", message = "y" })).StatusCode);
        }

        await containers.RabbitMqUygulamasiniDurdurAsync(Ct);
        await containers.RabbitMqUygulamasiniBaslatAsync(Ct);

        await using var tuketici = new AIHubFactory(containers) { QueueName = kuyruk };
        _ = tuketici.CreateClient();
        Assert.True(
            await TestVerisi.BekleAsync(async () => (await TestVerisi.KayitlariOkuAsync(containers, servis)).Count == 2, Uzun),
            $"Aracı yeniden başladıktan sonra kuyruktaki loglar yazılmadı. {await TestVerisi.KuyrukDurumuAsync(containers, kuyruk)}");
        await Task.Delay(500, Ct);
        Assert.Equal(["x", "y"], (await TestVerisi.KayitlariOkuAsync(containers, servis)).Select(k => k.Message).Order());
    }

    [Fact]
    public async Task AC10_Kuyruk_erisilemezse_503_ve_Retry_After_alir_ic_ayrinti_yok_kayit_olusmaz()
    {
        const string sifre = "GizliRabbit9";
        var servis = TestVerisi.YeniServisAdi();
        await using var factory = new AIHubFactory(containers)
        {
            ConsumerEnabled = false,
            RabbitMqSettings = new Dictionary<string, string?>
            {
                ["RabbitMq:Host"] = "127.0.0.1",
                ["RabbitMq:Port"] = "1",
                ["RabbitMq:UserName"] = "yok",
                ["RabbitMq:Password"] = sifre,
            },
        };
        var client = await factory.AnahtarliIstemciAsync(containers, servis);

        var isaret = "isaret-" + Guid.NewGuid();

        var yanit = await client.GonderAsync(new { level = "Error", message = isaret });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, yanit.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(5), yanit.Headers.RetryAfter?.Delta);
        Assert.Equal("application/problem+json", yanit.Content.Headers.ContentType?.MediaType);
        IcAyrintiIcermez(await yanit.Content.ReadAsStringAsync(Ct), "127.0.0.1", "RabbitMQ", sifre);
        await KayitOlusmadigiDogrulanirAsync(servis, isaret);
    }

    /// <summary>
    /// Reddedilen gönderim hiçbir yere sızmamıştır: gerçek kuyrukta yoktur ve tüketicisi açık bir host
    /// çalıştırıldığında da depoya yazılmaz (review F-8 — tüketici kapalıyken bakmak hiçbir şey kanıtlamazdı).
    /// </summary>
    private async Task KayitOlusmadigiDogrulanirAsync(string servis, string isaret)
    {
        Assert.DoesNotContain(await TestVerisi.KuyrukIcerigiAsync(containers), m => m.Govde.Contains(isaret, StringComparison.Ordinal));
        await using var tuketici = new AIHubFactory(containers);
        _ = tuketici.CreateClient();
        await Task.Delay(1000);
        Assert.Empty(await TestVerisi.KayitlariOkuAsync(containers, servis));
    }

    [Fact]
    public async Task AC10_Anahtar_deposu_erisilemezse_503_ve_Retry_After_alir_ic_ayrinti_yok()
    {
        const string olmayanDepo = "Host=127.0.0.1;Port=1;Username=yok;Password=GizliParola9;Timeout=2";
        await using var factory = new AIHubFactory(containers)
        {
            ConsumerEnabled = false,
            MigrateOnStartup = false,
            PostgresConnectionOverride = olmayanDepo,
        };
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", "aih_herhangi_bir_anahtar_000001");

        var isaret = "isaret-" + Guid.NewGuid();

        var yanit = await client.GonderAsync(new { level = LogLevel.Error.ToString(), message = isaret });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, yanit.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(5), yanit.Headers.RetryAfter?.Delta);
        Assert.Equal("application/problem+json", yanit.Content.Headers.ContentType?.MediaType);
        IcAyrintiIcermez(await yanit.Content.ReadAsStringAsync(Ct), "GizliParola9", "Port=1", "aih_herhangi_bir_anahtar_000001");
        // Bu host gerçek RabbitMQ'ya bağlı: kimliği doğrulanamayan gönderim kuyruğa da girmemiştir.
        Assert.DoesNotContain(await TestVerisi.KuyrukIcerigiAsync(containers), m => m.Govde.Contains(isaret, StringComparison.Ordinal));
    }

    [Fact]
    public async Task AC10_Anahtar_deposu_yanit_vermezse_yaklasik_2_sn_icinde_503_alir()
    {
        var servis = TestVerisi.YeniServisAdi();
        var postgres = containers.Postgres.GetConnectionString();
        await using var factory = new AIHubFactory(containers) { ConsumerEnabled = false, PostgresConnectionOverride = postgres };
        var client = await factory.AnahtarliIstemciAsync(containers, servis);
        var isaret = "isaret-" + Guid.NewGuid();

        // Depo donuk: TCP bağlantısı kurulur ama yanıt gelmez — "yavaş/erişilemez" depo (review F-6).
        await containers.Postgres.PauseAsync(Ct);
        HttpResponseMessage yanit;
        var sure = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            yanit = await client.GonderAsync(new { level = "Error", message = isaret });
            sure.Stop();
        }
        finally
        {
            await containers.Postgres.UnpauseAsync(Ct);
        }

        Assert.Equal(HttpStatusCode.ServiceUnavailable, yanit.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(5), yanit.Headers.RetryAfter?.Delta);
        // 2 sn zaman aşımı + CI payı; 5 sn'lik eşik bir gerilemeyi yeşil geçirirdi (review 2, B-4).
        Assert.True(sure.Elapsed < TimeSpan.FromSeconds(3), $"503 yanıtı {sure.Elapsed} sürdü.");
        IcAyrintiIcermez(await yanit.Content.ReadAsStringAsync(Ct), "Password", "Host=");
        Assert.DoesNotContain(await TestVerisi.KuyrukIcerigiAsync(containers), m => m.Govde.Contains(isaret, StringComparison.Ordinal));
    }

    internal static void IcAyrintiIcermez(string govde, params string[] yasakli)
    {
        Assert.DoesNotContain("Exception", govde);
        Assert.DoesNotContain("   at ", govde);
        foreach (var metin in yasakli)
        {
            Assert.DoesNotContain(metin, govde);
        }
    }
}

/// <summary>Başarısız depoya gelen en büyük parti; depo scoped olduğu için kayıt testler arası paylaşılan nesnededir.</summary>
internal sealed class BasarisizPartiKaydi
{
    private int _enBuyuk;

    public int EnBuyuk => Volatile.Read(ref _enBuyuk);

    public void Kaydet(int boyut)
    {
        int once;
        do
        {
            once = Volatile.Read(ref _enBuyuk);
        }
        while (boyut > once && Interlocked.CompareExchange(ref _enBuyuk, boyut, once) != once);
    }
}

internal sealed class HepBasarisizDepo(BasarisizPartiKaydi? partiler = null) : ILogEntryRepository
{
    public Task AddIfAbsentAsync(LogEntry entry, CancellationToken cancellationToken) =>
        throw new TimeoutException("Test: depo yazımı başarısız.");

    public Task AddRangeIfAbsentAsync(IReadOnlyList<LogEntry> entries, CancellationToken cancellationToken)
    {
        partiler?.Kaydet(entries.Count);
        throw new TimeoutException("Test: depo yazımı başarısız.");
    }
}
