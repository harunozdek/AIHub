using AIHub.Application.Abstractions;
using AIHub.Infrastructure.Health;
using AIHub.Infrastructure.LogSources;
using AIHub.Infrastructure.Messaging;
using AIHub.Infrastructure.Monitoring;
using AIHub.Infrastructure.Persistence;
using AIHub.Infrastructure.Queue;
using AIHub.Infrastructure.Security;
using AIHub.Infrastructure.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;
using StackExchange.Redis;

namespace AIHub.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // Bağlantı dizeleri depoda değil: geliştirmede user-secrets, üretimde ortam değişkeni (docs/security.md).
        var postgres = configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("ConnectionStrings:Postgres yapılandırılmamış.");
        var redisConnection = configuration.GetConnectionString("Redis")
            ?? throw new InvalidOperationException("ConnectionStrings:Redis yapılandırılmamış.");

        // Fabrika: anahtar sorgusu kendi kısa ömürlü bağlamını kullanır (ApiKeyStore). Bağlamın kendisi de
        // scoped olarak kayıtlı kalır (repository).
        services.AddDbContextFactory<AIHubDbContext>(o => o.UseNpgsql(postgres));
        services.AddScoped<ILogEntryRepository, LogEntryRepository>();
        services.AddScoped<IApiKeyStore, ApiKeyStore>();
        services.AddScoped<ILogEntryReader, LogEntryReader>();
        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<ILogSourceRepository, LogSourceRepository>();
        services.AddSingleton<IApiKeyFactory, ApiKeyFactory>();
        services.AddScoped<IMonitoredAppRepository, MonitoredAppRepository>();
        services.Configure<PasswordHashOptions>(configuration.GetSection(PasswordHashOptions.SectionName));
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();

        services.Configure<IngestionOptions>(configuration.GetSection(IngestionOptions.SectionName));
        services.AddSingleton<IConnectionMultiplexer>(_ =>
        {
            var redisOptions = ConfigurationOptions.Parse(redisConnection);
            redisOptions.AbortOnConnectFail = false;
            // Redis yokken komutlar kuyrukta bekletilmez, hemen başarısız olur: gönderen servis 503 alır
            // ve kendisi yeniden dener (Spec 0001, R-8). Bekletmek, kabul yanıtını geciktirirdi.
            redisOptions.BacklogPolicy = BacklogPolicy.FailFast;
            return ConnectionMultiplexer.Connect(redisOptions);
        });
        services.AddSingleton<ILogQueue, RedisLogQueue>();

        var ingestion = configuration.GetSection(IngestionOptions.SectionName).Get<IngestionOptions>() ?? new IngestionOptions();
        if (ingestion.ConsumerEnabled)
        {
            services.AddHostedService<LogStreamConsumer>();
        }

        // Sağlık denetimi (Spec 0005, ADR 0003): probe tek bir HttpClient taşır, worker yapılandırmayla kapatılabilir.
        services.Configure<MonitoringOptions>(configuration.GetSection(MonitoringOptions.SectionName));
        services.AddSingleton<IHealthProbe, HttpHealthProbe>();
        services.AddSingleton<IHostAddressResolver, DnsHostAddressResolver>();
        var monitoring = configuration.GetSection(MonitoringOptions.SectionName).Get<MonitoringOptions>() ?? new MonitoringOptions();
        if (monitoring.Enabled)
        {
            services.AddHostedService<HealthCheckWorker>();
        }

        // Spec 0018: anahtar kullanımı (ilk bağlantı kaydı, son log alınma) kabul yanıtından bağımsız boşaltılır.
        services.AddOptions<KeyUsageOptions>()
            .Bind(configuration.GetSection(KeyUsageOptions.SectionName))
            .Validate(
                o => o.FlushInterval > TimeSpan.Zero && o.FlushInterval < TimeSpan.FromMinutes(1),
                "KeyUsage:FlushInterval 0'dan büyük ve 1 dakikadan küçük olmalıdır (Spec 0018, R-2).")
            .ValidateOnStart();
        services.AddScoped<IKeyUsageStore, KeyUsageStore>();
        var keyUsage = configuration.GetSection(KeyUsageOptions.SectionName).Get<KeyUsageOptions>() ?? new KeyUsageOptions();
        if (keyUsage.Enabled)
        {
            services.AddHostedService<KeyUsageFlusher>();
        }

        AddRabbitMq(services, configuration);

        // Backend'in sağlık adresi (Spec 0008, R-1): iki denetim paralel koşar, her biri kendi süresiyle sınırlı.
        services.AddHealthChecks()
            .AddCheck<PostgresHealthCheck>("postgres", timeout: BagimlilikDenetimleri.Timeout)
            .AddCheck<RedisHealthCheck>("redis", timeout: BagimlilikDenetimleri.Timeout);

        return services;
    }

    /// <summary>
    /// RabbitMQ (Spec 0019): kapalıysa hiçbir şey yapmaz; açıksa ayarları doğrular ve bağlantı fabrikasını kaydeder.
    /// Açılışta bağlantı açılmaz — aracı çalışmıyorken backend açılır ve /health etkilenmez (R-8). Henüz kullanan
    /// bileşen yok; ilk kullanan spec Application'da kendi arayüzünü tanımlar (plan 0019, risk 3).
    /// </summary>
    private static void AddRabbitMq(IServiceCollection services, IConfiguration configuration)
    {
        // Önce yalnızca anahtar okunur: kapalıyken bölüm bağlanmaz, çevrilemeyen bir değer (ör. Port "abc") de
        // açılışı durdurmaz (R-6, AC-7; Review 1, F-2).
        if (!configuration.GetValue<bool>($"{RabbitMqOptions.SectionName}:Enabled"))
        {
            return;
        }

        var rabbitMq = configuration.GetSection(RabbitMqOptions.SectionName).Get<RabbitMqOptions>()!;

        var invalid = rabbitMq.InvalidFields();
        if (invalid.Count > 0)
        {
            // Geçersiz ayar geliştirici hatasıdır, gizlenmez (R-7, E-3). Mesaj yalnızca alan adlarını taşır.
            throw new InvalidOperationException($"RabbitMq yapılandırması geçersiz: {string.Join(", ", invalid)}.");
        }

        services.AddSingleton<IConnectionFactory>(new ConnectionFactory
        {
            HostName = rabbitMq.Host,
            Port = rabbitMq.Port,
            VirtualHost = rabbitMq.VirtualHost,
            UserName = rabbitMq.UserName,
            Password = rabbitMq.Password,
            ClientProvidedName = "AIHub.Api",
        });
    }

    /// <summary>Migration'ları uygular. Yalnızca yapılandırma açıkça istediğinde çağrılır.</summary>
    public static async Task MigrateDatabaseAsync(this IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AIHubDbContext>().Database.MigrateAsync();
    }
}
