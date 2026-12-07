using AIHub.Application.Abstractions;
using AIHub.Domain.Common;
using AIHub.Domain.Users;

namespace AIHub.Application.Users;

/// <param name="ActorIsSuperAdmin">
/// Panelden eklenirken ekleyen Süper Admin mi (Spec 0023, R-6). <c>true</c>: rol zorunludur. <c>false</c>: rol
/// gönderilemez, yeni kullanıcı "Yetkisiz" olur. <c>null</c>: panel dışı çağrı (açılıştaki ilk yönetici); verilen rol
/// kullanılır, verilmezse "Yetkisiz".
/// </param>
public sealed record CreateUserCommand(string? UserName, string? DisplayName, string? Password, Guid? CreatedBy, Guid? RoleId = null, bool? ActorIsSuperAdmin = null);

/// <summary>
/// Yeni kullanıcı ekler; bütün alan hataları birlikte döner (Spec 0004, R-7, AC-7). Rol kuralları Spec 0023, R-6:
/// rolü yalnızca Süper Admin seçer; Süper Admin olmayanın rol göndermesi yetki hatasıdır (E-1), sessizce yok sayılmaz.
/// </summary>
public sealed class CreateUserHandler(IUserRepository users, IRoleRepository roles, IPasswordHasher hasher, IClock clock)
{
    public async Task<Result<Guid>> HandleAsync(CreateUserCommand command, CancellationToken cancellationToken)
    {
        if (command.ActorIsSuperAdmin == false && command.RoleId is not null)
        {
            return Result<Guid>.Failure(UserErrors.Forbidden);
        }

        var errors = new List<Error>();
        var userName = UserName.Create(command.UserName);
        errors.AddRange(userName.Errors);
        if (PasswordPolicy.Validate(command.Password) is { } passwordError)
        {
            errors.Add(passwordError);
        }

        if (DisplayNamePolicy.Validate(command.DisplayName) is { } displayNameError)
        {
            errors.Add(displayNameError);
        }

        if (command.ActorIsSuperAdmin == true && command.RoleId is null)
        {
            errors.Add(UserErrors.RoleRequired);
        }
        else if (command.RoleId is { } roleId && await roles.FindByIdAsync(roleId, cancellationToken) is null)
        {
            errors.Add(UserErrors.RoleNotFound);
        }

        if (errors.Count > 0)
        {
            return Result<Guid>.Failure(errors);
        }

        var now = clock.UtcNow;
        var created = User.Create(Guid.CreateVersion7(now), userName.Value, command.DisplayName, hasher.Hash(command.Password!), now, command.CreatedBy,
            command.RoleId ?? Role.NoAccessId);
        if (!created.IsSuccess)
        {
            return Result<Guid>.Failure(created.Errors);
        }

        // Rolün varlığı ve ekleme, rol silmeyle aynı kilitte (review 1 F-2): silme ile ekleme yarışında ya rol bulunamaz
        // ya da silme "Bu rolde N kullanıcı var." ile reddedilir; yabancı anahtar ihlali (500) oluşmaz. Şifre hash'i
        // kilitten önce hesaplanır.
        return await users.RunSerializedAsync(async () =>
        {
            if (command.RoleId is { } roleId && await roles.FindByIdAsync(roleId, cancellationToken) is null)
            {
                return Result<Guid>.Failure(UserErrors.RoleNotFound);
            }

            if (await users.FindByNormalizedNameAsync(userName.Value.Normalized, cancellationToken) is not null)
            {
                return Result<Guid>.Failure(UserErrors.UserNameTaken);
            }

            return await users.AddAsync(created.Value, cancellationToken)
                ? Result<Guid>.Success(created.Value.Id)
                : Result<Guid>.Failure(UserErrors.UserNameTaken);
        }, cancellationToken);
    }
}
