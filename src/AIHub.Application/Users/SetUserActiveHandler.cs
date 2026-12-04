using AIHub.Application.Abstractions;
using AIHub.Domain.Common;

namespace AIHub.Application.Users;

/// <param name="ActorIsSuperAdmin">İşlemi yapan Süper Admin mi (Spec 0022, R-10).</param>
public sealed record SetUserActiveCommand(Guid UserId, bool Active, Guid ActorId, bool ActorIsSuperAdmin = false);

/// <summary>
/// Pasifleştirme ve yeniden etkinleştirme. Kullanıcı kendini ve son aktif kullanıcıyı
/// pasifleştiremez; pasifleştirme damgayı yeniler, açık oturum sonraki istekte düşer (Spec 0004, R-8).
/// Süper Admin bir kullanıcıyı yalnızca Süper Admin pasifleştirir ya da etkinleştirir; son aktif Süper Admin
/// pasifleştirilemez (Spec 0022, R-10). Kurallar aynı seri işlemde denetlenir: iki eşzamanlı istek son Süper Admin'i
/// birlikte pasifleştiremez.
/// </summary>
public sealed class SetUserActiveHandler(IUserRepository users, IClock clock)
{
    public Task<Result<bool>> HandleAsync(SetUserActiveCommand command, CancellationToken cancellationToken)
    {
        if (!command.Active && command.UserId == command.ActorId)
        {
            return Task.FromResult(Result<bool>.Failure(UserErrors.CannotDeactivateSelf));
        }

        return users.RunSerializedAsync(async () =>
        {
            var user = await users.FindByIdAsync(command.UserId, cancellationToken);
            if (user is null)
            {
                return Result<bool>.Failure(UserErrors.NotFound);
            }

            var targetIsSuperAdmin = (await users.FindRoleOfAsync(user.Id, cancellationToken))?.IsSuperAdmin == true;
            if (targetIsSuperAdmin && !command.ActorIsSuperAdmin)
            {
                return Result<bool>.Failure(UserErrors.Forbidden);
            }

            if (user.IsActive == command.Active)
            {
                return Result<bool>.Success(true);
            }

            if (command.Active)
            {
                user.Activate();
            }
            else
            {
                if (await users.CountActiveAsync(cancellationToken) <= 1)
                {
                    return Result<bool>.Failure(UserErrors.CannotDeactivateLastActive);
                }

                if (targetIsSuperAdmin && await users.CountActiveSuperAdminsAsync(cancellationToken) <= 1)
                {
                    return Result<bool>.Failure(UserErrors.CannotDeactivateLastSuperAdmin);
                }

                user.Deactivate(command.ActorId, clock.UtcNow);
            }

            await users.SaveChangesAsync(cancellationToken);
            return Result<bool>.Success(true);
        }, cancellationToken);
    }
}
