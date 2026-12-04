using AIHub.Application.Abstractions;

namespace AIHub.Application.Users;

/// <summary>Giriş yapan kullanıcının kendisi: panel menüyü ve düğmeleri buna göre gösterir (Spec 0022, R-9; 0024).</summary>
public sealed record CurrentUser(
    Guid Id,
    string UserName,
    string DisplayName,
    string RoleName,
    bool IsSuperAdmin,
    IReadOnlyList<string> Permissions);

/// <summary>
/// Kendi bilgisini okumak yalnızca giriş ister (R-6). Yetki listesi etkin listedir: Yönet'in kapsadığı Görüntüle
/// dahil; Süper Admin için yetki listesinin tamamı.
/// </summary>
public sealed class CurrentUserHandler(IUserRepository users)
{
    public async Task<CurrentUser?> HandleAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (await users.FindWithRoleAsync(userId, cancellationToken) is not var (user, role))
        {
            return null;
        }

        return new CurrentUser(user.Id, user.UserName, user.DisplayName, role.Name, role.IsSuperAdmin, role.EffectivePermissions());
    }
}
