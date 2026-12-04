using System.Net;
using AIHub.Api.Tests.Altyapi;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AIHub.Api.Tests;

// Spec 0021, AC-6 — kuyruk üst sınırı: sınıra ulaşılınca gönderim 503 alır, kuyruk değişmez; kuyruk boşalınca aynı
// host yeniden başlatılmadan kabul eder. Sınır küçük (5) ve önbellek süresi 0: sınır testte kesin davranır.
[Trait("Category", "Integration")]
[Collection(IngestionCollection.Name)]
public sealed class KuyrukSiniriTestleri(ContainerFixture containers)
{
    private const int Sinir = 5;
    private static readonly TimeSpan Kisa = TimeSpan.FromSeconds(15);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AC6_Sinira_ulasinca_503_kuyruk_degismez_bosalinca_kabul_edilir()
    {
        var servis = TestVerisi.YeniServisAdi();
        var kuyruk = "aihub.logs.test-" + Guid.NewGuid().ToString("N")[..8];
        var kayitlar = new BellekLogSaglayici();
        var sinirAyari = new Dictionary<string, string?>
        {
            ["Ingestion:MaxQueueLength"] = Sinir.ToString(),
            ["Ingestion:QueueDepthCacheTtl"] = "00:00:00",
        };

        // Tüketicisi kapalı host: kuyruk dolar ve dolu kalır.
        await using var temel = new AIHubFactory(containers)
        {
            ConsumerEnabled = false,
            QueueName = kuyruk,
            Settings = sinirAyari,
            TestServices = s => s.AddSingleton<ILoggerProvider>(kayitlar),
        };
        await using var factory = temel.WithWebHostBuilder(b => b.ConfigureLogging(l => l.AddFilter<BellekLogSaglayici>(null, LogLevel.Trace)));
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", await TestVerisi.AnahtarEkleAsync(containers, servis));

        for (var i = 0; i < Sinir; i++)
        {
            Assert.Equal(HttpStatusCode.Accepted, (await client.GonderAsync(new { level = "Info", message = $"dolu-{i}" })).StatusCode);
        }

        var reddedilen = "sinir-asildi-" + Guid.NewGuid();
        var yanit = await client.GonderAsync(new { level = "Error", message = reddedilen });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, yanit.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(5), yanit.Headers.RetryAfter?.Delta);
        DayaniklilikTestleri.IcAyrintiIcermez(await yanit.Content.ReadAsStringAsync(Ct), "RabbitMQ", "kuyruk", "MaxQueueLength", "üst sınır");
        Assert.Equal((uint)Sinir, (await TestVerisi.KuyrukSayilariAsync(containers, kuyruk)).Hazir);
        Assert.DoesNotContain(await TestVerisi.KuyrukIcerigiAsync(containers, kuyruk), m => m.Govde.Contains(reddedilen, StringComparison.Ordinal));
        Assert.Contains(kayitlar.Satirlar, s => s.StartsWith("Warning ", StringComparison.Ordinal) && s.Contains("üst sınıra ulaştı", StringComparison.Ordinal));

        // Kuyruk ayrı bir tüketici host'uyla boşalır; ilk host yeniden başlatılmadan gönderimi yine kabul eder.
        await using (var tuketici = new AIHubFactory(containers) { QueueName = kuyruk, Settings = sinirAyari })
        {
            _ = tuketici.CreateClient();
            Assert.True(await TestVerisi.BekleAsync(async () => (await TestVerisi.KayitlariOkuAsync(containers, servis)).Count == Sinir, Kisa),
                "Dolu kuyruktaki loglar yazılmadı.");

            Assert.Equal(HttpStatusCode.Accepted, (await client.GonderAsync(new { level = "Info", message = "bosaldiktan-sonra" })).StatusCode);
            Assert.True(await TestVerisi.BekleAsync(
                async () => (await TestVerisi.KayitlariOkuAsync(containers, servis)).Any(k => k.Message == "bosaldiktan-sonra"), Kisa),
                "Kuyruk boşaldıktan sonra kabul edilen log yazılmadı.");
        }

        // Kabul edilmiş hiçbir log silinmedi; reddedilen yazılmadı.
        // (Sınırda gidip gelmenin log seli üretmediği ayrı testtedir.)
        var yazilanlar = await TestVerisi.KayitlariOkuAsync(containers, servis);
        Assert.Equal(Sinir + 1, yazilanlar.Count);
        Assert.DoesNotContain(yazilanlar, k => k.Message == reddedilen);
    }

    /// <summary>
    /// Review 1, F-3: kuyruk sınırda gidip gelirken (bir mesaj tüketilir, bir gönderim kabul edilir) kabul kararı
    /// değişmez ama "üst sınıra ulaştı" uyarısı tekrar tekrar yazılmaz; "altına indi" yalnızca %95'in altında yazılır.
    /// </summary>
    [Fact]
    public async Task Sinirda_gidip_gelirken_uyari_bir_kez_yazilir()
    {
        const int sinir = 20;
        var servis = TestVerisi.YeniServisAdi();
        var kuyruk = "aihub.logs.test-" + Guid.NewGuid().ToString("N")[..8];
        var kayitlar = new BellekLogSaglayici();
        await using var temel = new AIHubFactory(containers)
        {
            ConsumerEnabled = false,
            QueueName = kuyruk,
            Settings = new Dictionary<string, string?>
            {
                ["Ingestion:MaxQueueLength"] = sinir.ToString(),
                ["Ingestion:QueueDepthCacheTtl"] = "00:00:00",
            },
            TestServices = s => s.AddSingleton<ILoggerProvider>(kayitlar),
        };
        await using var factory = temel.WithWebHostBuilder(b => b.ConfigureLogging(l => l.AddFilter<BellekLogSaglayici>(null, LogLevel.Trace)));
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", await TestVerisi.AnahtarEkleAsync(containers, servis));
        for (var i = 0; i < sinir; i++)
        {
            Assert.Equal(HttpStatusCode.Accepted, (await client.GonderAsync(new { level = "Info", message = $"dolu-{i}" })).StatusCode);
        }

        await using var baglanti = await containers.RabbitMqBaglantisiAsync(Ct);
        await using var kanal = await baglanti.CreateChannelAsync(cancellationToken: Ct);
        for (var tur = 0; tur < 5; tur++)
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GonderAsync(new { level = "Info", message = $"red-{tur}" })).StatusCode);
            // Bir mesaj tüketilir: derinlik 19 olur (sınırın altında ama %95'in altında değil); gönderim yeniden kabul edilir.
            Assert.NotNull(await kanal.BasicGetAsync(kuyruk, autoAck: true, Ct));
            Assert.Equal(HttpStatusCode.Accepted, (await client.GonderAsync(new { level = "Info", message = $"kabul-{tur}" })).StatusCode);
        }

        Assert.Single(kayitlar.Satirlar, s => s.Contains("üst sınıra ulaştı", StringComparison.Ordinal));
        Assert.DoesNotContain(kayitlar.Satirlar, s => s.Contains("üst sınırın altına indi", StringComparison.Ordinal));
    }
}
