using AIHub.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;
using Testcontainers.RabbitMq;

namespace AIHub.Api.Tests;

/// <summary>
/// Bu test sınıfının RabbitMQ konteynerinin TEK yaşam döngüsü sahibi (docs/testing.md): başlatır ve — hata
/// dahil — durdurur. İmaj compose.yaml'daki ile aynıdır.
/// </summary>
public sealed class RabbitMqKonteyneri : IAsyncLifetime
{
    public const string Kullanici = "aihub-test";
    public const string Sifre = "aihub-test-sifresi";

    public RabbitMqContainer Konteyner { get; } = new RabbitMqBuilder("rabbitmq:4.1.8-management")
        .WithUsername(Kullanici)
        .WithPassword(Sifre)
        .Build();

    public async ValueTask InitializeAsync() => await Konteyner.StartAsync();

    public async ValueTask DisposeAsync() => await Konteyner.DisposeAsync();
}

// Spec 0019, AC-10 (C-7 revize): backend'in kaydettiği bağlantı yapılandırmasıyla gerçek bir aracıya bağlanılır.
[Trait("Category", "Integration")]
public sealed class RabbitMqBaglantiTestleri(RabbitMqKonteyneri araci) : IClassFixture<RabbitMqKonteyneri>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AC10_Kayitli_ayarlarla_araciya_baglanti_acilir()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Postgres"] = "Host=localhost;Database=kayit_testi",
            ["ConnectionStrings:Redis"] = "127.0.0.1:1",
            ["RabbitMq:Enabled"] = "true",
            ["RabbitMq:Host"] = araci.Konteyner.Hostname,
            ["RabbitMq:Port"] = araci.Konteyner.GetMappedPublicPort(5672).ToString(),
            ["RabbitMq:UserName"] = RabbitMqKonteyneri.Kullanici,
            ["RabbitMq:Password"] = RabbitMqKonteyneri.Sifre,
        }).Build();
        await using var provider = new ServiceCollection().AddInfrastructure(configuration).BuildServiceProvider();

        var fabrika = provider.GetRequiredService<IConnectionFactory>();
        await using var baglanti = await fabrika.CreateConnectionAsync(Ct);
        await using var kanal = await baglanti.CreateChannelAsync(cancellationToken: Ct);

        Assert.True(baglanti.IsOpen);
        Assert.True(kanal.IsOpen);
    }
}
