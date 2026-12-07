using AIHub.Application.Abstractions;
using AIHub.Domain.Common;

namespace AIHub.Application.Roles;

/// <summary>
/// Sabit olmayan ve hiçbir kullanıcısı (aktif ya da pasif) olmayan rolü siler (Spec 0023, R-3). Kullanıcı sayısı, o role
/// atama yapan isteklerle aynı kilit altında okunur (plan 0023, risk 7).
/// </summary>
public sealed class DeleteRoleHandler(IUserRepository users, IRoleRepository roles)
{
    public Task<Result<bool>> HandleAsync(Guid roleId, CancellationToken cancellationToken) =>
        users.RunSerializedAsync(async () =>
        {
            var role = await roles.FindByIdAsync(roleId, cancellationToken);
            if (role is null)
            {
                return Result<bool>.Failure(RoleErrors.NotFound);
            }

            if (role.IsFixed)
            {
                return Result<bool>.Failure(RoleErrors.Fixed);
            }

            var userCount = await roles.CountUsersAsync(roleId, cancellationToken);
            if (userCount > 0)
            {
                return Result<bool>.Failure(RoleErrors.InUse(userCount));
            }

            roles.Remove(role);
            await roles.SaveChangesAsync(cancellationToken);
            return Result<bool>.Success(true);
        }, cancellationToken);
}
