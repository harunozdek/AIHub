namespace AIHub.Application.Abstractions;

/// <summary>Bir anahtarın boşaltmalar arasındaki kullanımı: ilk ve son kabul zamanı.</summary>
public sealed record KeyUsage(Guid KeyId, string ServiceName, DateTimeOffset FirstAt, DateTimeOffset LastAt);

public interface IKeyUsageStore
{
    /// <summary>
    /// Kullanımları kalıcı yapar (Spec 0018, R-1, R-2). Tek bir veritabanı işleminde ilk kez kullanılan anahtarları
    /// işaretler ve her biri için <paramref name="writeConnectionLog"/>'u ServiceName ile çağırır. Biri başarısız olursa
    /// işlem geri alınır: işaret konmaz, kayıt bir sonraki denemede yazılır. Ardından kaynakların son log alınmasını
    /// ileri alır (geri almaz). Depo erişilemezse ya da kayıt yazılamazsa <c>false</c> döner; hata fırlatmaz.
    /// </summary>
    Task<bool> RecordAsync(
        IReadOnlyCollection<KeyUsage> usages,
        Func<string, CancellationToken, Task<bool>> writeConnectionLog,
        CancellationToken cancellationToken);
}
