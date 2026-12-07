using AIHub.Application.Abstractions;
using AIHub.Domain.Common;

namespace AIHub.Application.Users;

/// <param name="ActorIsSuperAdmin">İşlemi yapan Süper Admin mi; uç bunu zaten ister, handler da denetler.</param>
public sealed record ChangeUserRoleCommand(Guid UserId, Guid? RoleId, Guid ActorId, bool ActorIsSuperAdmin);

/// <summary>
/// Kullanıcının rolünü değiştirir (Spec 0023, R-5). Yalnızca Süper Admin; kendi rolünü değiştiremez; son aktif Süper Admin
/// başka role alınamaz (her zaman en az bir aktif Süper Admin, Spec 0022). Pasif kullanıcının rolü de değişir. Kurallar
/// pasifleştirmeyle aynı seri işlemde denetlenir: iki Süper Admin aynı anda birbirini başka role alamaz.
/// </summary>
public sealed class ChangeUserRoleHandler(IUserRepository users, IRoleRepository roles)
{
    public async Task<Result<bool>> HandleAsync(ChangeUserRoleCommand command, CancellationToken cancellationToken)
    {
        if (!command.ActorIsSuperAdmin)
        {
            return Result<bool>.Failure(UserErrors.Forbidden);
        }

        if (command.RoleId is not { } roleId)
        {
            return Result<bool>.Failure(UserErrors.RoleRequired);
        }

        if (command.UserId == command.ActorId)
        {
            return Result<bool>.Failure(UserErrors.CannotChangeOwnRole);
        }

        return await users.RunSerializedAsync(async () =>
        {
            var user = await users.FindByIdAsync(command.UserId, cancellationToken);
            if (user is null)
            {
                return Result<bool>.Failure(UserErrors.NotFound);
            }

            var target = await roles.FindByIdAsync(roleId, cancellationToken);
            if (target is null)
            {
                return Result<bool>.Failure(UserErrors.RoleNotFound);
            }

            if (user.RoleId == roleId)
            {
                return Result<bool>.Success(true);
            }

            var currentIsSuperAdmin = (await users.FindRoleOfAsync(user.Id, cancellationToken))?.IsSuperAdmin == true;
            if (currentIsSuperAdmin && !target.IsSuperAdmin && user.IsActive
                && await users.CountActiveSuperAdminsAsync(cancellationToken) <= 1)
            {
                return Result<bool>.Failure(UserErrors.CannotRemoveLastSuperAdmin);
            }

            user.ChangeRole(roleId);
            await users.SaveChangesAsync(cancellationToken);
            return Result<bool>.Success(true);
        }, cancellationToken);
    }
}
