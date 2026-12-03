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

    /// <summary>
    /// Tüketicinin onaylamadan elinde tutabileceği en fazla mesaj. En az <see cref="BatchSize"/> olmalıdır; varsayılan
    /// iki katıdır, böylece bir parti yazılırken sonraki parti toplanabilir (plan 0021).
    /// </summary>
    public int PrefetchCount { get; set; } = 400;

    /// <summary>Bir partideki en fazla log (Spec 0021, C-1, R-1).</summary>
    public int BatchSize { get; set; } = 200;

    /// <summary>Partinin ilk logundan sonra en çok bu kadar beklenir, eldekiler yazılır (Spec 0021, C-1, R-2).</summary>
    public TimeSpan BatchMaxWait { get; set; } = TimeSpan.FromMilliseconds(250);

    /// <summary>Kuyrukta bekleyen log sayısı bu sınıra ulaşınca gönderim 503 alır (Spec 0021, C-2, R-5).</summary>
    public long MaxQueueLength { get; set; } = 1_000_000;

    /// <summary>Kuyruk derinliğinin önbellek süresi; sınır en çok bu süre içinde gelenler kadar aşılabilir (plan 0021, risk 1).</summary>
    public TimeSpan QueueDepthCacheTtl { get; set; } = TimeSpan.FromMilliseconds(100);

    /// <summary>Geçersiz alanların yapılandırma adları (Spec 0021, R-6).</summary>
    public IReadOnlyList<string> InvalidFields()
    {
        var invalid = new List<string>();
        if (BatchSize <= 0)
        {
            invalid.Add($"{SectionName}:BatchSize (0'dan büyük olmalı)");
        }

        if (BatchMaxWait <= TimeSpan.Zero)
        {
            invalid.Add($"{SectionName}:BatchMaxWait (0'dan büyük olmalı)");
        }

        if (MaxQueueLength <= 0)
        {
            invalid.Add($"{SectionName}:MaxQueueLength (0'dan büyük olmalı)");
        }

        if (PrefetchCount < BatchSize || PrefetchCount > ushort.MaxValue)
        {
            invalid.Add($"{SectionName}:PrefetchCount (en az BatchSize, en çok {ushort.MaxValue} olmalı)");
        }

        if (QueueDepthCacheTtl < TimeSpan.Zero)
        {
            invalid.Add($"{SectionName}:QueueDepthCacheTtl (negatif olamaz)");
        }

        return invalid;
    }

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
