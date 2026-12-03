using System.Net;
using System.Net.Sockets;
using AIHub.Api.Tests.Altyapi;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AIHub.Api.Tests;

// RabbitMQ'nun uygulamanın açılışına etkisi.
// - Spec 0020 AC-8 (Spec 0019 AC-6/AC-7'nin yerine): ayar bölümü yokken ya da kapalıyken açılış durur.
// - Spec 0019 AC-9 / Spec 0020 AC-7: ayarlar geçerli ama aracı çalışmıyorken uygulama açılır, panel çalışır,
//   /health sağlıksız döner ve loglarda şifre geçmez. Aracı, dinlemeyen bir loopback portuyla temsil edilir.
[Trait("Category", "Integration")]
[Collection(IngestionCollection.Name)]
public sealed class RabbitMqAcilisTestleri(ContainerFixture containers)
{
    private const string Sifre = "acilis-sifresi-0020";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AC8_Bolum_yokken_uygulama_acilmaz_ve_rabbitmq_gerektigini_soyler()
    {
        await using var factory = new AIHubFactory(containers) { ConsumerEnabled = false, RabbitMqSettings = new Dictionary<string, string?>() };

        var hata = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains("Log kabulü RabbitMQ gerektirir", TumMesajlar(hata));
    }

    [Fact]
    public async Task AC8_Kapaliyken_uygulama_acilmaz_ve_sifre_mesajda_yok()
    {
        var ayarlar = new Dictionary<string, string?>(containers.RabbitMqAyarlari())
        {
            ["RabbitMq:Enabled"] = "false",
            ["RabbitMq:Password"] = Sifre,
        };
        await using var factory = new AIHubFactory(containers) { ConsumerEnabled = false, RabbitMqSettings = ayarlar };

        var hata = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        var mesaj = TumMesajlar(hata);
        Assert.Contains("Log kabulü RabbitMQ gerektirir", mesaj);
        Assert.Contains("RabbitMq:Enabled", mesaj);
        Assert.DoesNotContain(Sifre, mesaj);
    }

    [Fact]
    public async Task AC7_Araci_yokken_uygulama_acilir_panel_calisir_saglik_saglıksiz_ve_loglarda_sifre_yok()
    {
        var kayitlar = new BellekLogSaglayici();
        await using var temel = new AIHubFactory(containers)
        {
            RabbitMqSettings = new Dictionary<string, string?>
            {
                ["RabbitMq:Host"] = "127.0.0.1",
                ["RabbitMq:Port"] = BosPort().ToString(),
                ["RabbitMq:UserName"] = "acilis-kullanici",
                ["RabbitMq:Password"] = Sifre,
            },
            TestServices = s => s.AddSingleton<ILoggerProvider>(kayitlar),
        };
        await using var factory = temel.WithWebHostBuilder(b =>
            // Yakalayıcı her seviyeyi görür: yapılandırmadaki "Default: Information" kuralı yalnızca öteki
            // sağlayıcılara uygulanır; sağlayıcıya özel kural önce gelir (0019 Review 1, F-4).
            b.ConfigureLogging(l => l.AddFilter<BellekLogSaglayici>(null, LogLevel.Trace)));

        var saglik = await factory.CreateClient().GetAsync("/health", Ct);
        var panel = await temel.PanelIstemcisi().GetAsync("/api/panel/services", Ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, saglik.StatusCode);
        Assert.Equal("Unhealthy", await saglik.Content.ReadAsStringAsync(Ct));
        Assert.Equal(HttpStatusCode.OK, panel.StatusCode);
        // Tüketici aracıya bağlanmayı denedi ve başarısızlığı logladı; hiçbir satırda şifre yok (R-11).
        Assert.True(await TestVerisi.BekleAsync(
            () => Task.FromResult(kayitlar.Satirlar.Any(s => s.Contains("RabbitMQ kuyruğu okunamıyor", StringComparison.Ordinal))),
            TimeSpan.FromSeconds(10)));
        Assert.DoesNotContain(kayitlar.Satirlar, s => s.Contains(Sifre, StringComparison.Ordinal));
    }

    private static string TumMesajlar(Exception hata)
    {
        var mesajlar = new List<string>();
        for (Exception? e = hata; e is not null; e = e.InnerException)
        {
            mesajlar.Add(e.Message);
        }

        return string.Join(" | ", mesajlar);
    }

    /// <summary>Kimsenin dinlemediği bir loopback portu: aracı çalışmıyormuş gibi.</summary>
    private static int BosPort()
    {
        using var dinleyici = new TcpListener(IPAddress.Loopback, 0);
        dinleyici.Start();
        return ((IPEndPoint)dinleyici.LocalEndpoint).Port;
    }
}
