using AIHub.Api.Tests.Altyapi;
using AIHub.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;

namespace AIHub.Api.Tests;

// Spec 0019, AC-10 (C-7 revize): backend'in kaydettiği bağlantı yapılandırmasıyla gerçek bir aracıya bağlanılır.
// Spec 0020'den beri aracı koleksiyonun ortak konteyneridir (ContainerFixture).
[Trait("Category", "Integration")]
[Collection(IngestionCollection.Name)]
public sealed class RabbitMqBaglantiTestleri(ContainerFixture containers)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AC10_Kayitli_ayarlarla_araciya_baglanti_acilir()
    {
        var ayarlar = new Dictionary<string, string?>(containers.RabbitMqAyarlari())
        {
            ["ConnectionStrings:Postgres"] = "Host=localhost;Database=kayit_testi",
        };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(ayarlar).Build();
        await using var provider = new ServiceCollection().AddLogging().AddInfrastructure(configuration).AddLogIngestion(configuration)
            .BuildServiceProvider();

        var fabrika = provider.GetRequiredService<IConnectionFactory>();
        await using var baglanti = await fabrika.CreateConnectionAsync(Ct);
        await using var kanal = await baglanti.CreateChannelAsync(cancellationToken: Ct);

        Assert.True(baglanti.IsOpen);
        Assert.True(kanal.IsOpen);
    }
}
