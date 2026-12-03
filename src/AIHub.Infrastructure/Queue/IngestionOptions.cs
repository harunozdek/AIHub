namespace AIHub.Infrastructure.Queue;

public sealed class IngestionOptions
{
    public const string SectionName = "Ingestion";

    /// <summary>Kabul edilen logların RabbitMQ kuyruğu (Spec 0020, ADR 0004).</summary>
    public string QueueName { get; set; } = "aihub.logs";

    /// <summary>Okunamayan ya da deponun kalıcı olarak reddettiği mesajların kuyruğu (R-4).</summary>
    public string DeadLetterQueueName { get; set; } = "aihub.logs.dead";

    /// <summary>Kuyruğa alma (bağlantı, yayın ve aracı onayı) bu sürede bitmezse gönderim 503 alır (plan 0020, risk 2).</summary>
    public TimeSpan PublishTimeout { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>Tüketicinin onaylamadan elinde tutabileceği en fazla mesaj.</summary>
    public ushort PrefetchCount { get; set; } = 50;

    public bool ConsumerEnabled { get; set; } = true;

    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMilliseconds(200);

    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Anahtar sorgusu bu sürede bitmezse gönderim 503 alır (Spec 0001, Constraints).</summary>
    public TimeSpan KeyLookupTimeout { get; set; } = TimeSpan.FromSeconds(2);

    // Geçiş boşaltması (Spec 0020, R-9): Redis Stream'de kalan loglar yalnızca okunur, yeni log yazılmaz.

    public bool RedisDrainEnabled { get; set; } = true;

    public string StreamKey { get; set; } = "aihub:logs";

    public string DeadLetterStreamKey { get; set; } = "aihub:logs:dead";

    public string ConsumerGroup { get; set; } = "aihub-persist";

    /// <summary>Yeniden başlatmada kendi bekleyen kayıtlarını bulabilmesi için sabit olmalıdır.</summary>
    public string ConsumerName { get; set; } = Environment.MachineName;

    public int DrainBatchSize { get; set; } = 50;
}
