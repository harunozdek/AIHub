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

namespace AIHub.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Kalıcılık, güvenlik, izleme ve PostgreSQL sağlık denetimi. Log kuyruğu burada değil, yalnızca Api'nin çağırdığı
    /// <see cref="AddLogIngestion"/>'dadır: kuyruk kullanmayan araçlar (ör. DemoSeed) RabbitMQ ayarı istemez (plan 0020, risk 8).
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // Bağlantı dizeleri depoda değil: geliştirmede user-secrets, üretimde ortam değişkeni (docs/security.md).
        var postgres = configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("ConnectionStrings:Postgres yapılandırılmamış.");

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

        // Anahtar sorgusunun süresi de bu bölümdedir (ApiKeyStore).
        services.Configure<IngestionOptions>(configuration.GetSection(IngestionOptions.SectionName));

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

        // Backend'in sağlık adresi (Spec 0008, R-1): denetimler paralel koşar, her biri kendi süresiyle sınırlı.
        services.AddHealthChecks()
            .AddCheck<PostgresHealthCheck>("postgres", timeout: BagimlilikDenetimleri.Timeout);

        return services;
    }

    /// <summary>
    /// Log kuyruğu (Spec 0020, ADR 0004): RabbitMQ zorunludur. Ayar bölümü yoksa, kapalıysa ya da bir alanı geçersizse
    /// açılış durur (R-8); mesaj yalnızca alan adlarını taşır, şifreyi taşımaz (R-11). Açılışta aracıya bağlanılmaz:
    /// aracı kapalıyken backend açılır (R-6), bağlantı ilk kullanımda kurulur.
    /// </summary>
    public static IServiceCollection AddLogIngestion(this IServiceCollection services, IConfiguration configuration)
    {
        const string Required = "Log kabulü RabbitMQ gerektirir (Spec 0020)";
        var section = configuration.GetSection(RabbitMqOptions.SectionName);
        if (!section.Exists())
        {
            throw new InvalidOperationException($"{Required}: {RabbitMqOptions.SectionName} ayar bölümü yapılandırılmamış.");
        }

        // Önce yalnızca anahtar okunur: kapalıyken çevrilemeyen bir değer (ör. Port "abc") asıl hatayı gizlemez.
        if (!configuration.GetValue($"{RabbitMqOptions.SectionName}:Enabled", true))
        {
            throw new InvalidOperationException($"{Required}: {RabbitMqOptions.SectionName}:Enabled false olamaz.");
        }

        var rabbitMq = section.Get<RabbitMqOptions>()!;
        var invalid = rabbitMq.InvalidFields();
        if (invalid.Count > 0)
        {
            // Geçersiz ayar geliştirici hatasıdır, gizlenmez (Spec 0019 R-7). Mesaj yalnızca alan adlarını taşır.
            throw new InvalidOperationException($"{Required}; {RabbitMqOptions.SectionName} yapılandırması geçersiz: {string.Join(", ", invalid)}.");
        }

        var ingestion = configuration.GetSection(IngestionOptions.SectionName).Get<IngestionOptions>() ?? new IngestionOptions();
        var invalidIngestion = ingestion.InvalidFields();
        if (invalidIngestion.Count > 0)
        {
            // Spec 0021, R-6: parti ve kuyruk sınırı ayarları açılışta doğrulanır.
            throw new InvalidOperationException($"{IngestionOptions.SectionName} yapılandırması geçersiz: {string.Join(", ", invalidIngestion)}.");
        }

        services.AddSingleton<IConnectionFactory>(rabbitMq.CreateFactory(ingestion.PublishTimeout));
        services.AddSingleton<RabbitMqConnection>();
        services.AddSingleton<QueueDepthGuard>();
        services.AddSingleton<ILogQueue, RabbitMqLogQueue>();
        if (ingestion.ConsumerEnabled)
        {
            services.AddHostedService<RabbitMqLogConsumer>();
        }

        if (ingestion.RedisDrainEnabled)
        {
            services.AddHostedService<RedisStreamDrainer>();
        }

        services.AddHealthChecks()
            .AddCheck<RabbitMqHealthCheck>("rabbitmq", timeout: BagimlilikDenetimleri.Timeout);

        return services;
    }

    /// <summary>Migration'ları uygular. Yalnızca yapılandırma açıkça istediğinde çağrılır.</summary>
    public static async Task MigrateDatabaseAsync(this IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AIHubDbContext>().Database.MigrateAsync();
    }
}
