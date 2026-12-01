using AIHub.Domain.Common;

namespace AIHub.Application.Abstractions;

/// <summary>Eşleşen aktif anahtar: kimliği (Spec 0018, ilk kullanım) ve bağlı olduğu ServiceName.</summary>
public sealed record ApiKeyMatch(Guid KeyId, string ServiceName);

public interface IApiKeyStore
{
    /// <summary>
    /// Ham anahtarın kimliğini ve bağlı olduğu ServiceName'i verir. Anahtar tanınmıyorsa veya iptal edilmişse
    /// başarılı sonuç <c>null</c> taşır — ikisi dışarıdan ayırt edilemez. Depo erişilemezse
    /// <see cref="Ingestion.IngestionErrors.KeyStoreUnavailable"/> döner (Spec 0001, R-8).
    /// </summary>
    Task<Result<ApiKeyMatch?>> FindAsync(string rawApiKey, CancellationToken cancellationToken);
}
