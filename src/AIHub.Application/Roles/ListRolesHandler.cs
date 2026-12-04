using System.Globalization;
using AIHub.Application.Abstractions;
using AIHub.Domain.Users;

namespace AIHub.Application.Roles;

/// <summary>
/// Rol listesi (Spec 0023, R-4): önce Süper Admin, sonra Yetkisiz, sonra öteki roller ada göre Türkçe alfabetik
/// (Ç, C ile D arasında; Ö, Ş, Ü kendi yerlerinde; büyük/küçük harf duyarsız; review 1 F-1).
/// </summary>
public sealed class ListRolesHandler(IRoleRepository roles)
{
    private static readonly StringComparer TurkceSira = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), ignoreCase: true);

    public async Task<IReadOnlyList<RoleSummary>> HandleAsync(CancellationToken cancellationToken)
    {
        var all = await roles.ListWithUserCountsAsync(cancellationToken);
        return all
            .OrderBy(r => r.Role.Id == Role.SuperAdminId ? 0 : r.Role.Id == Role.NoAccessId ? 1 : 2)
            .ThenBy(r => r.Role.Name, TurkceSira)
            .Select(r => new RoleSummary(
                r.Role.Id,
                r.Role.Name,
                r.Role.IsFixed,
                r.Role.IsSuperAdmin,
                r.Role.IsSuperAdmin ? [] : [.. r.Role.Permissions],
                r.Role.EffectivePermissions(),
                r.UserCount))
            .ToArray();
    }
}
