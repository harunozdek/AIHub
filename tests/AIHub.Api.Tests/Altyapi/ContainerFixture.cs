using RabbitMQ.Client;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;
using Testcontainers.Redis;

namespace AIHub.Api.Tests.Altyapi;

/// <summary>
/// PostgreSQL, RabbitMQ ve Redis container'larının TEK yaşam döngüsü sahibi (docs/testing.md): koşu başında
/// başlatır, sonunda — hata dahil — durdurur. Her koşu taze container'larla, yani taze şemayla başlar
/// (Resource hygiene, kural 5). Redis yalnızca geçiş boşaltması testleri içindir (Spec 0020, R-9).
/// </summary>
public sealed class ContainerFixture : IAsyncLifetime
{
    public const string RabbitMqKullanici = "aihub-test";
    public const string RabbitMqSifre = "aihub-test-sifresi";

    public PostgreSqlContainer Postgres { get; } = new PostgreSqlBuilder("postgres:17-alpine").Build();

    /// <summary>İmaj compose.yaml'daki ile aynıdır.</summary>
    public RabbitMqContainer RabbitMq { get; } = new RabbitMqBuilder("rabbitmq:4.1.8-management")
        .WithUsername(RabbitMqKullanici)
        .WithPassword(RabbitMqSifre)
        .Build();

    public RedisContainer Redis { get; } = new RedisBuilder("redis:7-alpine").Build();

    public int RabbitMqPort => RabbitMq.GetMappedPublicPort(5672);

    /// <summary>Backend'e verilen RabbitMQ ayarları (Spec 0020, R-8).</summary>
    public IReadOnlyDictionary<string, string?> RabbitMqAyarlari() => new Dictionary<string, string?>
    {
        ["RabbitMq:Host"] = RabbitMq.Hostname,
        ["RabbitMq:Port"] = RabbitMqPort.ToString(),
        ["RabbitMq:VirtualHost"] = "/",
        ["RabbitMq:UserName"] = RabbitMqKullanici,
        ["RabbitMq:Password"] = RabbitMqSifre,
    };

    /// <summary>Testin kendi gözlem bağlantısı (kuyruğa bakma, doğrudan yayın).</summary>
    public Task<IConnection> RabbitMqBaglantisiAsync(CancellationToken cancellationToken) =>
        new ConnectionFactory
        {
            HostName = RabbitMq.Hostname,
            Port = RabbitMqPort,
            UserName = RabbitMqKullanici,
            Password = RabbitMqSifre,
            ClientProvidedName = "test-gozlemci",
        }.CreateConnectionAsync(cancellationToken);

    /// <summary>
    /// Aracıyı konteyner içinde durdurur ve yeniden başlatır (plan 0020, risk 7): konteyner durdurulursa eşlenen port
    /// değişirdi. Kalıcı mesajlar diskten geri yüklenir.
    /// </summary>
    public async Task RabbitMqUygulamasiniDurdurAsync(CancellationToken cancellationToken) =>
        await RabbitMqCtlAsync("stop_app", cancellationToken);

    public async Task RabbitMqUygulamasiniBaslatAsync(CancellationToken cancellationToken)
    {
        await RabbitMqCtlAsync("start_app", cancellationToken);
        await RabbitMqCtlAsync("await_startup", cancellationToken);
    }

    private async Task RabbitMqCtlAsync(string komut, CancellationToken cancellationToken)
    {
        var sonuc = await RabbitMq.ExecAsync(["rabbitmqctl", komut], cancellationToken);
        if (sonuc.ExitCode != 0)
        {
            throw new InvalidOperationException($"rabbitmqctl {komut} başarısız ({sonuc.ExitCode}): {sonuc.Stderr}");
        }
    }

    public async ValueTask InitializeAsync() =>
        await Task.WhenAll(Postgres.StartAsync(), RabbitMq.StartAsync(), Redis.StartAsync());

    public async ValueTask DisposeAsync()
    {
        await Postgres.DisposeAsync();
        await RabbitMq.DisposeAsync();
        await Redis.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class IngestionCollection : ICollectionFixture<ContainerFixture>
{
    public const string Name = "Ingestion";
}
