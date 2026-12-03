using AIHub.Application.Ingestion;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace AIHub.Infrastructure.Queue;

/// <summary>
/// Geçiş boşaltması (Spec 0020, R-9; ADR 0004): log kuyruğu RabbitMQ'ya taşınmadan önce Redis Stream'e girmiş
/// logları veritabanına yazar. Redis'e yeni log yazılmaz; stream boşalınca boşaltıcı biter (plan 0020, risk 3).
/// Kayıpsızlık eski tüketicinin kuralıyla aynıdır: girdi yalnızca depo yazımı bittikten sonra onaylanıp silinir,
/// depo idempotent olduğu için tekrar ikinci satır üretmez. Dead-letter stream'ine dokunulmaz.
/// </summary>
internal sealed class RedisStreamDrainer(
    IConfiguration configuration,
    IServiceScopeFactory scopeFactory,
    IOptions<IngestionOptions> options,
    ILogger<RedisStreamDrainer> logger) : BackgroundService
{
    private readonly IngestionOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var connectionString = configuration.GetConnectionString("Redis");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            logger.LogInformation("Redis yapılandırılmamış; geçiş boşaltması atlandı.");
            return;
        }

        // Geçici bir göç bileşeni backend'i düşürmemeli (R-9): BackgroundService'ten kaçan istisna host'u durdurur.
        // Bozuk bağlantı dizesi yeniden denemeyle düzelmez; boşaltma hata kaydıyla atlanır (review 1, F-4).
        ConnectionMultiplexer redis;
        try
        {
            var redisOptions = ConfigurationOptions.Parse(connectionString);
            redisOptions.AbortOnConnectFail = false;
            redisOptions.BacklogPolicy = BacklogPolicy.FailFast;
            redis = await ConnectionMultiplexer.ConnectAsync(redisOptions);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // İstisna mesajı bağlantı dizesini (şifre dahil) taşıyabilir: yalnızca türü yazılır.
            logger.LogError("Redis bağlantı ayarı kullanılamıyor ({Error}); geçiş boşaltması atlandı.", ex.GetType().Name);
            return;
        }

        await using var _ = redis;
        var retryDelay = _options.PollInterval;
        var groupReady = false;
        var drained = 0;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var db = redis.GetDatabase();
                if (!groupReady)
                {
                    if (!await db.KeyExistsAsync(_options.StreamKey))
                    {
                        logger.LogInformation("Redis Stream'de boşaltılacak log yok.");
                        return;
                    }

                    await EnsureGroupAsync(db);
                    groupReady = true;
                }

                var entries = await ReadNextBatchAsync(db);
                if (entries.Length == 0)
                {
                    logger.LogInformation("Redis Stream boşaltması tamamlandı; {Count} log veritabanına yazıldı.", drained);
                    return;
                }

                foreach (var entry in entries)
                {
                    await ProcessAsync(db, entry, stoppingToken);
                    drained++;
                }

                retryDelay = _options.PollInterval;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (RedisServerException ex) when (ex.Message.StartsWith("NOGROUP", StringComparison.Ordinal))
            {
                logger.LogWarning("Tüketici grubu bulunamadı; yeniden oluşturulacak.");
                groupReady = false;
            }
            catch (Exception ex)
            {
                // Redis erişilemezken açılış ve log kabulü etkilenmez; boşaltma artan aralıkla yeniden denenir (R-9).
                logger.LogWarning(ex, "Redis Stream boşaltılamadı; {Delay} sonra yeniden denenecek. Onaylanmamış kayıtlar beklemede kalır.", retryDelay);
                await Task.Delay(retryDelay, stoppingToken).ContinueWith(_ => { }, TaskScheduler.Default);
                retryDelay = TimeSpan.FromTicks(Math.Min(retryDelay.Ticks * 2, _options.MaxRetryDelay.Ticks));
            }
        }
    }

    private async Task EnsureGroupAsync(IDatabase db)
    {
        try
        {
            // "0": grup hiç kurulmamışsa okunmamış girdiler de boşaltılır.
            await db.StreamCreateConsumerGroupAsync(_options.StreamKey, _options.ConsumerGroup, "0", createStream: false);
        }
        catch (RedisServerException ex) when (ex.Message.StartsWith("BUSYGROUP", StringComparison.Ordinal))
        {
        }
    }

    private async Task<StreamEntry[]> ReadNextBatchAsync(IDatabase db)
    {
        // 1) Bu tüketicinin daha önce okuyup onaylamadığı girdiler.
        var pending = await db.StreamReadGroupAsync(_options.StreamKey, _options.ConsumerGroup, _options.ConsumerName, "0", _options.DrainBatchSize);
        if (pending.Length > 0)
        {
            return pending;
        }

        // 2) Eski sürümün tüketicilerinde onaylanmadan kalmış girdiler. Redis'e artık kimse yazmadığı ve geçiş tek
        // örnek varsaydığı için boşta kalma süresi beklenmez.
        var claimed = await db.StreamAutoClaimAsync(_options.StreamKey, _options.ConsumerGroup, _options.ConsumerName,
            0, "0-0", _options.DrainBatchSize);
        if (claimed.ClaimedEntries.Length > 0)
        {
            return claimed.ClaimedEntries;
        }

        // 3) Hiç okunmamış girdiler.
        return await db.StreamReadGroupAsync(_options.StreamKey, _options.ConsumerGroup, _options.ConsumerName, ">", _options.DrainBatchSize);
    }

    private async Task ProcessAsync(IDatabase db, StreamEntry entry, CancellationToken cancellationToken)
    {
        var payload = entry["payload"];
        var logEntry = payload.IsNullOrEmpty ? null : QueuedMessages.TryDecode((byte[])payload!);

        if (logEntry is null)
        {
            await DeadLetterAsync(db, entry, payload, "çözülemedi");
        }
        else
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<PersistLogHandler>().HandleAsync(logEntry, cancellationToken);
            }
            catch (Exception ex) when (QueuedMessages.IsPermanentDataError(ex))
            {
                logger.LogError(ex, "Stream girdisi {EntryId} depoya yazılamaz.", entry.Id);
                await DeadLetterAsync(db, entry, payload, "depo reddetti");
            }
        }

        // Yalnızca depo yazımı bittikten sonra: onayla ve stream'den sil.
        await db.StreamAcknowledgeAsync(_options.StreamKey, _options.ConsumerGroup, entry.Id);
        await db.StreamDeleteAsync(_options.StreamKey, [entry.Id]);
    }

    private async Task DeadLetterAsync(IDatabase db, StreamEntry entry, RedisValue payload, string reason)
    {
        logger.LogError("Stream girdisi {EntryId} dead-letter stream'e taşındı: {Reason}.", entry.Id, reason);
        await db.StreamAddAsync(_options.DeadLetterStreamKey,
            [new NameValueEntry("source_id", entry.Id), new NameValueEntry("reason", reason), new NameValueEntry("payload", payload)]);
    }
}
