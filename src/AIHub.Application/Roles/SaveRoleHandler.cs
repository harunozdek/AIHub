using AIHub.Application.Abstractions;
using AIHub.Domain.Common;
using AIHub.Domain.Users;

namespace AIHub.Application.Roles;

/// <param name="RoleId">Düzenlenecek rol; <c>null</c> ise yeni rol oluşturulur.</param>
public sealed record SaveRoleCommand(Guid? RoleId, string? Name, IReadOnlyList<string>? Permissions);

/// <summary>
/// Rol oluşturur ya da sabit olmayan bir rolü düzenler (Spec 0023, R-2). Bütün alan hataları birlikte döner. Ad tekilliği
/// kullanıcı yönetimi kilidi altında denetlenir (plan 0023, risk 7). Değişiklik o roldeki kullanıcıların bir sonraki
/// isteğinde etkilidir (Spec 0022, R-8).
/// </summary>
public sealed class SaveRoleHandler(IUserRepository users, IRoleRepository roles, IClock clock)
{
    public async Task<Result<Guid>> HandleAsync(SaveRoleCommand command, CancellationToken cancellationToken)
    {
        var errors = RoleNamePolicy.Validate(command.Name, command.Permissions);
        if (errors.Count > 0)
        {
            return Result<Guid>.Failure(errors);
        }

        var name = command.Name!.Trim();
        var permissions = command.Permissions ?? [];
        return await users.RunSerializedAsync(async () =>
        {
            Role? role = null;
            if (command.RoleId is { } id)
            {
                role = await roles.FindByIdAsync(id, cancellationToken);
                if (role is null)
                {
                    return Result<Guid>.Failure(RoleErrors.NotFound);
                }

                if (role.IsFixed)
                {
                    return Result<Guid>.Failure(RoleErrors.Fixed);
                }
            }

            var sameName = await roles.FindByNormalizedNameAsync(Role.Normalize(name), cancellationToken);
            if (sameName is not null && sameName.Id != role?.Id)
            {
                return Result<Guid>.Failure(RoleErrors.NameTaken);
            }

            if (role is null)
            {
                var now = clock.UtcNow;
                role = Role.Create(Guid.CreateVersion7(now), name, permissions, now);
                roles.Add(role);
            }
            else
            {
                role.Update(name, permissions);
            }

            await roles.SaveChangesAsync(cancellationToken);
            return Result<Guid>.Success(role.Id);
        }, cancellationToken);
    }
}
