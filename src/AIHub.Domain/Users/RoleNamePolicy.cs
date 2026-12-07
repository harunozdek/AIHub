using AIHub.Domain.Common;

namespace AIHub.Domain.Users;

/// <summary>
/// Rol adı ve yetki seçimi kuralı (Spec 0023, R-2): ad kırpılarak saklanır, boş olamaz, en fazla
/// <see cref="NameMaxLength"/> karakterdir; yetki seçimi yalnızca sabit yetki listesinden olabilir, boş olabilir.
/// Adın tekilliği depoya bakmayı gerektirir; handler denetler.
/// </summary>
public static class RoleNamePolicy
{
    public const int NameMaxLength = 50;

    public static IReadOnlyList<Error> Validate(string? name, IEnumerable<string>? permissions)
    {
        var errors = new List<Error>();
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > NameMaxLength)
        {
            errors.Add(new Error("name.length", $"Rol adı boş olamaz ve en fazla {NameMaxLength} karakter olabilir.", "name"));
        }

        if (permissions?.Any(code => !Permissions.IsKnown(code)) == true)
        {
            errors.Add(new Error("permissions.unknown", "Yetki seçimi yalnızca tanımlı yetkilerden olabilir.", "permissions"));
        }

        return errors;
    }
}
