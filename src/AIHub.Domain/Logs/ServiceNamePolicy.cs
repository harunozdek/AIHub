using AIHub.Domain.Common;

namespace AIHub.Domain.Logs;

/// <summary>
/// ServiceName kuralı tek yerde (Spec 0005, R-1; Spec 0017, R-1): kırpılarak saklanır, kırpılmış hâliyle boş
/// olamaz ve <see cref="MaxLength"/> karakteri aşamaz. Biçim kuralı yoktur (plan 0005, risk 3).
/// </summary>
public static class ServiceNamePolicy
{
    public const int MaxLength = 200;

    public static Error? Validate(string? serviceName)
    {
        var name = serviceName?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            return new Error("serviceName.required", "ServiceName boş olamaz.", "serviceName");
        }

        return name.Length > MaxLength
            ? new Error("serviceName.length", $"ServiceName en fazla {MaxLength} karakter olabilir.", "serviceName")
            : null;
    }
}
