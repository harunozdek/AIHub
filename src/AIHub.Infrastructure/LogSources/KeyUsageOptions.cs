namespace AIHub.Infrastructure.LogSources;

public sealed class KeyUsageOptions
{
    public const string SectionName = "KeyUsage";

    /// <summary>
    /// Kullanım tamponunun boşaltılma aralığı. "Son log alınma" en fazla 1 dakika geriden gelebilir (Spec 0018, R-2).
    /// 30 sn, boşaltmanın kendi süresine pay bırakır: normal yolda gecikme aralık + boşaltma süresidir. Bir boşaltma
    /// başarısız olursa kullanım bir sonraki aralığa kalır ve o durumda 1 dakika aşılabilir (kabul edildi; 0018 review 1
    /// N-1). Açılışta 0'dan büyük ve 1 dakikadan küçük olduğu doğrulanır.
    /// </summary>
    public TimeSpan FlushInterval { get; set; } = TimeSpan.FromSeconds(30);

    public bool Enabled { get; set; } = true;
}
