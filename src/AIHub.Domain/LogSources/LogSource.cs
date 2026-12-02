using AIHub.Domain.Common;
using AIHub.Domain.Logs;
using AIHub.Domain.Monitoring;

namespace AIHub.Domain.LogSources;

/// <summary>
/// Log kaynağı: API anahtarıyla log gönderen bir ServiceName (Spec 0017, R-1). Anahtarın kendisi burada
/// tutulmaz; kaynak kimin eklediğini ve anahtara yapılan son işlemi (R-6) taşır. Aktif/İptal durumu
/// anahtarlardan hesaplanır (plan 0017, Yaklaşım).
/// </summary>
public sealed class LogSource
{
    private LogSource(Guid id, string serviceName, DateTimeOffset createdAt, Guid createdBy)
    {
        Id = id;
        ServiceName = serviceName;
        CreatedAt = createdAt;
        CreatedBy = createdBy;
        KeyAction = LogSourceKeyAction.Generated;
        KeyActionAt = createdAt;
        KeyActionBy = createdBy;
    }

    public Guid Id { get; private set; }

    public string ServiceName { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid CreatedBy { get; private set; }

    public LogSourceKeyAction KeyAction { get; private set; }

    public DateTimeOffset KeyActionAt { get; private set; }

    public Guid KeyActionBy { get; private set; }

    /// <summary>
    /// Kaynağın anahtarıyla kabul edilen en son gönderimin zamanı; hiç log gelmediyse boş (Spec 0018, R-2). Kaynakta
    /// tutulur, bu yüzden anahtar yenilense ya da iptal edilse de korunur. Kullanım tamponu boşaltılınca ileri alınır.
    /// </summary>
    public DateTimeOffset? LastLogReceivedAt { get; private set; }

    /// <summary>Yeni kaynak, anahtarı üretilmiş olarak doğar (R-2).</summary>
    public static Result<LogSource> Create(Guid id, string? serviceName, DateTimeOffset now, Guid createdBy)
    {
        if (ServiceNamePolicy.Validate(serviceName) is { } error)
        {
            return Result<LogSource>.Failure(error);
        }

        var name = serviceName!.Trim();
        if (IsReserved(name))
        {
            return Result<LogSource>.Failure(
                new Error("serviceName.reserved", "Bu ad AIHub'ın kendisine ayrılmıştır; log kaynağı olarak eklenemez.", "serviceName"));
        }

        return Result<LogSource>.Success(new LogSource(id, name, now.ToUniversalTime(), createdBy));
    }

    /// <summary>AIHub'ın kendi adları log kaynağı olamaz: dışarıdaki bir uygulama AIHub adına log yazamasın (E-2).</summary>
    public static bool IsReserved(string serviceName) =>
        serviceName == SystemActor.ApiServiceName || serviceName == SystemActor.PanelServiceName;

    public void KeyGenerated(Guid by, DateTimeOffset now) => Record(LogSourceKeyAction.Generated, by, now);

    public void KeyRevoked(Guid by, DateTimeOffset now) => Record(LogSourceKeyAction.Revoked, by, now);

    private void Record(LogSourceKeyAction action, Guid by, DateTimeOffset now)
    {
        KeyAction = action;
        KeyActionAt = now.ToUniversalTime();
        KeyActionBy = by;
    }
}
