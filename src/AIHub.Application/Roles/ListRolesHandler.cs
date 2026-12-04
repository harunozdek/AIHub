using AIHub.Application.Abstractions;
using AIHub.Domain.Users;

namespace AIHub.Application.Roles;

/// <summary>
/// Rol listesi (Spec 0023, R-4): önce Süper Admin, sonra Yetkisiz, sonra öteki roller ada göre alfabetik.
/// </summary>
public sealed class ListRolesHandler(IRoleRepository roles)
{
    public async Task<IReadOnlyList<RoleSummary>> HandleAsync(CancellationToken cancellationToken)
    {
        var all = await roles.ListWithUserCountsAsync(cancellationToken);
        return all
            .OrderBy(r => r.Role.Id == Role.SuperAdminId ? 0 : r.Role.Id == Role.NoAccessId ? 1 : 2)
            .ThenBy(r => r.Role.NormalizedName, StringComparer.Ordinal)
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
