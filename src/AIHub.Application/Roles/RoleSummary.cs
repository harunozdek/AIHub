namespace AIHub.Application.Roles;

/// <summary>
/// Roller ekranının satırı (Spec 0023, R-4). <paramref name="Permissions"/> rolde seçili kodlardır (düzenleme penceresi
/// bunları işaretler); <paramref name="EffectivePermissions"/> Yönet'in kapsadığı Görüntüle dahil karşılanan kodlardır,
/// Süper Admin için hepsi.
/// </summary>
public sealed record RoleSummary(
    Guid Id,
    string Name,
    bool IsFixed,
    bool IsSuperAdmin,
    IReadOnlyList<string> Permissions,
    IReadOnlyList<string> EffectivePermissions,
    int UserCount);
