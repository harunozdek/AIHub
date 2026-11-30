using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using AIHub.Api.Tests.Altyapi;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace AIHub.Api.Tests;

// Spec 0019 — RabbitMQ'nun uygulamanın açılışına etkisi: bölüm yokken (AC-6) ve ayarlar geçerli ama aracı
// çalışmıyorken (AC-9) uygulama açılır, /health sağlıklı döner, loglarda şifre geçmez. Aracı, dinlemeyen bir
// loopback portuyla temsil edilir; RabbitMQ konteyneri gerekmez.
[Trait("Category", "Integration")]
[Collection(IngestionCollection.Name)]
public sealed class RabbitMqAcilisTestleri(ContainerFixture containers)
{
    private const string Sifre = "acilis-sifresi-0019";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AC6_Bolum_yokken_uygulama_acilir_ve_saglik_saglikli()
    {
        await using var factory = new AIHubFactory(containers) { ConsumerEnabled = false };

        var yanit = await factory.CreateClient().GetAsync("/health", Ct);

        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        Assert.Equal("Healthy", await yanit.Content.ReadAsStringAsync(Ct));
        Assert.Null(factory.Services.GetService<IConnectionFactory>());
    }

    [Fact]
    public async Task AC9_Araci_yokken_uygulama_acilir_saglik_saglikli_ve_loglarda_sifre_yok()
    {
        var kayitlar = new BellekLogSaglayici();
        await using var temel = new AIHubFactory(containers)
        {
            ConsumerEnabled = false,
            TestServices = s => s.AddSingleton<ILoggerProvider>(kayitlar),
        };
        await using var factory = temel.WithWebHostBuilder(b =>
        {
            b.UseSetting("RabbitMq:Enabled", "true");
            b.UseSetting("RabbitMq:Host", "127.0.0.1");
            b.UseSetting("RabbitMq:Port", BosPort().ToString());
            b.UseSetting("RabbitMq:UserName", "acilis-kullanici");
            b.UseSetting("RabbitMq:Password", Sifre);
            // Yakalayıcı her seviyeyi görür: yapılandırmadaki "Default: Information" kuralı yalnızca öteki
            // sağlayıcılara uygulanır; sağlayıcıya özel kural önce gelir (Review 1, F-4).
            b.ConfigureLogging(l => l.AddFilter<BellekLogSaglayici>(null, LogLevel.Trace));
        });

        var yanit = await factory.CreateClient().GetAsync("/health", Ct);

        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        Assert.Equal("Healthy", await yanit.Content.ReadAsStringAsync(Ct));
        Assert.NotNull(factory.Services.GetService<IConnectionFactory>());
        Assert.Contains(kayitlar.Satirlar, s => s.StartsWith("Debug ", StringComparison.Ordinal) || s.StartsWith("Trace ", StringComparison.Ordinal));
        Assert.DoesNotContain(kayitlar.Satirlar, s => s.Contains(Sifre, StringComparison.Ordinal));
    }

    /// <summary>Kimsenin dinlemediği bir loopback portu: aracı çalışmıyormuş gibi.</summary>
    private static int BosPort()
    {
        using var dinleyici = new TcpListener(IPAddress.Loopback, 0);
        dinleyici.Start();
        return ((IPEndPoint)dinleyici.LocalEndpoint).Port;
    }

    private sealed class BellekLogSaglayici : ILoggerProvider
    {
        public ConcurrentQueue<string> Satirlar { get; } = new();

        public ILogger CreateLogger(string categoryName) => new Kaydedici(this, categoryName);

        public void Dispose()
        {
        }

        private sealed class Kaydedici(BellekLogSaglayici saglayici, string kategori) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                saglayici.Satirlar.Enqueue($"{logLevel} {kategori} {formatter(state, exception)} {exception}");
        }
    }
}
