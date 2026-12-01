namespace AIHub.Infrastructure.LogSources;

public sealed class KeyUsageOptions
{
    public const string SectionName = "KeyUsage";

    /// <summary>
    /// Kullanım tamponunun boşaltılma aralığı. "Son log alınma" en fazla 1 dakika geriden gelebilir (Spec 0018, R-2);
    /// 30 sn bu sınırın yarısıdır, bir boşaltma başarısız olsa bile sonraki sınır içinde kalır.
    /// </summary>
    public TimeSpan FlushInterval { get; set; } = TimeSpan.FromSeconds(30);

    public bool Enabled { get; set; } = true;
}
