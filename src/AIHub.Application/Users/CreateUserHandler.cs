using AIHub.Application.Abstractions;
using AIHub.Domain.Common;
using AIHub.Domain.Users;

namespace AIHub.Application.Users;

/// <summary>
/// Rol verilmezse kullanıcı "Tam yetki" rolünü alır: rol seçimi Spec 0023'te gelene kadar bugünkü erişim korunur
/// (Spec 0022, R-5). İlk yönetici Süper Admin rolüyle oluşturulur.
/// </summary>
public sealed record CreateUserCommand(string? UserName, string? DisplayName, string? Password, Guid? CreatedBy, Guid? RoleId = null);

/// <summary>Yeni kullanıcı ekler; bütün alan hataları birlikte döner (Spec 0004, R-7, AC-7).</summary>
public sealed class CreateUserHandler(IUserRepository users, IPasswordHasher hasher, IClock clock)
{
    public async Task<Result<Guid>> HandleAsync(CreateUserCommand command, CancellationToken cancellationToken)
    {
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

        if (errors.Count > 0)
        {
            return Result<Guid>.Failure(errors);
        }

        if (await users.FindByNormalizedNameAsync(userName.Value.Normalized, cancellationToken) is not null)
        {
            return Result<Guid>.Failure(UserErrors.UserNameTaken);
        }

        var now = clock.UtcNow;
        var created = User.Create(Guid.CreateVersion7(now), userName.Value, command.DisplayName, hasher.Hash(command.Password!), now, command.CreatedBy,
            command.RoleId ?? Role.FullAccessId);
        if (!created.IsSuccess)
        {
            return Result<Guid>.Failure(created.Errors);
        }

        return await users.AddAsync(created.Value, cancellationToken)
            ? Result<Guid>.Success(created.Value.Id)
            : Result<Guid>.Failure(UserErrors.UserNameTaken);
    }
}
