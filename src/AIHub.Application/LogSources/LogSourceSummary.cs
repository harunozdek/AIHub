using AIHub.Domain.LogSources;

namespace AIHub.Application.LogSources;

/// <summary>
/// "Log kaynakları" ekranının bir satırı (Spec 0017, R-5, R-6). Kişiler görünen adlarıyladır; anahtar yoktur. Son log
/// alınma hiç log gelmediyse boştur (Spec 0018, R-2).
/// </summary>
public sealed record LogSourceSummary(
    Guid Id,
    string ServiceName,
    bool HasActiveKey,
    DateTimeOffset CreatedAt,
    string? CreatedBy,
    LogSourceKeyAction KeyAction,
    DateTimeOffset KeyActionAt,
    string? KeyActionBy,
    DateTimeOffset? LastLogReceivedAt);

/// <summary>
/// Üretilen anahtar: ham değer yalnızca bu yanıtta, bir kez taşınır (Spec 0017, R-2). Kayıt yazdırılırsa
/// ham anahtar görünmez.
/// </summary>
public sealed record IssuedLogSourceKey(Guid Id, string ServiceName, string ApiKey)
{
    public override string ToString() => $"IssuedLogSourceKey {{ Id = {Id}, ServiceName = {ServiceName}, ApiKey = *** }}";
}
