using AIHub.Application.Abstractions;

namespace AIHub.Application.Users;

/// <summary>
/// Panel oturumunun bu istekteki hali: kim, hangi rol, hangi yetkiler (Spec 0022, R-6, R-8). Yetki token'a yazılmaz;
/// her istekte depodan okunur, rol değişikliği bu yüzden bir sonraki istekte etkilidir (ADR 0005).
/// </summary>
public sealed record PanelSession(Guid UserId, string RoleName, bool IsSuperAdmin, IReadOnlyList<string> Permissions)
{
    private readonly HashSet<string> _set = Permissions.ToHashSet(StringComparer.Ordinal);

    /// <summary>Yetki istenen kodu karşılıyor mu (Yönet ⊇ Görüntüle zaten <see cref="Permissions"/> içindedir).</summary>
    public bool Has(string permission) => IsSuperAdmin || _set.Contains(permission);
}

/// <summary>
/// Her panel isteğinde: token'ın sahibi hâlâ aktif mi, damgası güncel mi? Pasifleştirme ve şifre
/// değişikliği damgayı yenilediği için eski oturumlar burada düşer (Spec 0004, R-8, R-9). Aynı sorguda kullanıcının
/// rolü de okunur ve etkin yetkileri döner (Spec 0022, R-8).
/// </summary>
public sealed class PanelSessionValidator(IUserRepository users)
{
    public async Task<PanelSession?> ValidateAsync(Guid userId, Guid securityStamp, CancellationToken cancellationToken)
    {
        if (await users.FindWithRoleAsync(userId, cancellationToken) is not var (user, role)
            || !user.IsActive
            || user.SecurityStamp != securityStamp)
        {
            return null;
        }

        return new PanelSession(user.Id, role.Name, role.IsSuperAdmin, role.EffectivePermissions());
    }

    public async Task<bool> IsValidAsync(Guid userId, Guid securityStamp, CancellationToken cancellationToken) =>
        await ValidateAsync(userId, securityStamp, cancellationToken) is not null;
}
