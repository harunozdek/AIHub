namespace AIHub.Infrastructure.Persistence;

/// <summary>
/// Bir servise bağlı API anahtarı. Ham anahtar saklanmaz, yalnızca SHA-256 hash'i (docs/security.md).
/// Anahtarlar "Log kaynakları" ekranından üretilir ve iptal edilir (Spec 0017, <see cref="LogSourceRepository"/>).
/// </summary>
public sealed class ServiceApiKey
{
    public Guid Id { get; set; }

    public required string ServiceName { get; set; }

    public required byte[] KeyHash { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }
}
