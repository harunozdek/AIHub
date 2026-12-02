namespace AIHub.Application.Abstractions;

/// <summary>Bir anahtarın boşaltmalar arasındaki kullanımı: ilk ve son kabul zamanı.</summary>
public sealed record KeyUsage(Guid KeyId, string ServiceName, DateTimeOffset FirstAt, DateTimeOffset LastAt);

public interface IKeyUsageStore
{
    /// <summary>
    /// Kullanımları kalıcı yapar (Spec 0018, R-1, R-2). İlk kez kullanılan her anahtar için
    /// <paramref name="writeConnectionLog"/>'u ServiceName ile çağırır ve yalnızca kaydı yazılabilen anahtarı işaretler.
    /// Yazılamayan anahtar işaretsiz kalır, kaydı bir sonraki denemede yazılır; başka bir anahtarın işaretini etkilemez.
    /// Ardından kaynakların son log alınmasını her durumda ileri alır (geri almaz). Depo erişilemezse ya da bir kayıt
    /// yazılamazsa <c>false</c> döner; hata fırlatmaz.
    /// </summary>
    Task<bool> RecordAsync(
        IReadOnlyCollection<KeyUsage> usages,
        Func<string, CancellationToken, Task<bool>> writeConnectionLog,
        CancellationToken cancellationToken);
}
