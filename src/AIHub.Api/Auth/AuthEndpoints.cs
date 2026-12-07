using System.Globalization;
using System.Security.Claims;
using AIHub.Application.Users;
using AIHub.Domain.Users;

namespace AIHub.Api.Auth;

/// <summary>
/// Yerel giriş ve kullanıcı yönetimi (Spec 0004, ADR 0002). Giriş anonimdir; geri kalan her uç panel
/// oturumu ister. Yanıtlar önbelleğe alınmaz.
/// </summary>
internal static class AuthEndpoints
{
    public sealed record LoginRequest(string? UserName, string? Password);

    public sealed record CreateUserRequest(string? UserName, string? DisplayName, string? Password, Guid? RoleId);

    public sealed record ChangeRoleRequest(Guid? RoleId);

    public sealed record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/auth/login", LoginAsync).AllowAnonymous().AddEndpointFilter(NoStore);

        var panel = app.MapGroup("/api")
            .RequireAuthorization(AuthSchemes.PanelPolicy)
            .AddEndpointFilter(NoStore);
        // Spec 0022, R-6: endpoint ↔ yetki eşlemesi.
        panel.MapGet("/users", ListAsync).RequirePermission(Permissions.UsersView);
        panel.MapPost("/users", CreateAsync).RequirePermission(Permissions.UsersManage);
        panel.MapPost("/users/{id:guid}/deactivate", (Guid id, HttpContext http, SetUserActiveHandler handler, CancellationToken ct) => SetActiveAsync(id, false, http, handler, ct)).RequirePermission(Permissions.UsersManage);
        panel.MapPost("/users/{id:guid}/activate", (Guid id, HttpContext http, SetUserActiveHandler handler, CancellationToken ct) => SetActiveAsync(id, true, http, handler, ct)).RequirePermission(Permissions.UsersManage);
        // Spec 0023, R-5, R-8: kullanıcıya rol atamayı yalnızca Süper Admin yapar.
        panel.MapPut("/users/{id:guid}/role", ChangeRoleAsync).RequireSuperAdmin();
        panel.MapGet("/me", MeAsync).AllowAnyPanelUser();
        panel.MapPost("/me/password", ChangePasswordAsync).AllowAnyPanelUser();
        return app;
    }

    private static async ValueTask<object?> NoStore(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        context.HttpContext.Response.Headers.CacheControl = "no-store";
        return await next(context);
    }

    /// <summary>Her başarısızlık aynı durum ve aynı gövdeyi alır (Spec 0004, R-2, AC-3). Gövde loglanmaz.</summary>
    private static async Task<IResult> LoginAsync(LoginRequest? request, LoginHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new LoginCommand(request?.UserName, request?.Password), cancellationToken);
        if (!result.IsSuccess)
        {
            return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: UserErrors.InvalidCredentials.Message);
        }

        var login = result.Value;
        return Results.Ok(new { token = login.Token.Token, expiresAt = login.Token.ExpiresAt, displayName = login.DisplayName, userId = login.UserId });
    }

    private static async Task<IResult> ListAsync(ListUsersHandler handler, CancellationToken cancellationToken) =>
        Results.Ok(await handler.HandleAsync(cancellationToken));

    /// <summary>
    /// Spec 0023, R-6: Süper Admin rolü seçer (zorunlu); Süper Admin olmayanın eklediği kullanıcı "Yetkisiz" olur ve rol
    /// göndermesi 0022'nin sabit 403'üyle reddedilir (E-1).
    /// </summary>
    private static async Task<IResult> CreateAsync(CreateUserRequest? request, HttpContext http, CreateUserHandler handler, CancellationToken cancellationToken)
    {
        var actorIsSuperAdmin = http.PanelSession()?.IsSuperAdmin == true;
        var result = await handler.HandleAsync(
            new CreateUserCommand(request?.UserName, request?.DisplayName, request?.Password, UserIdOf(http.User), request?.RoleId, actorIsSuperAdmin),
            cancellationToken);
        if (result.IsSuccess)
        {
            return Results.Created($"/api/users/{result.Value}", new { id = result.Value });
        }

        return result.Errors.Contains(UserErrors.Forbidden)
            ? Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: PanelForbiddenResultHandler.Title)
            : ProblemResponses.Validation(result.Errors, "Kullanıcı eklenemedi.");
    }

    /// <summary>
    /// Spec 0023, R-5: rol seçilmezse ya da rol yoksa 400 (alan: roleId); kullanıcı yoksa 404; kendi rolü ve son aktif Süper
    /// Admin 409, sebep başlıkta (plan 0023, risk 6).
    /// </summary>
    private static async Task<IResult> ChangeRoleAsync(Guid id, ChangeRoleRequest? request, HttpContext http, ChangeUserRoleHandler handler, CancellationToken cancellationToken)
    {
        var actorIsSuperAdmin = http.PanelSession()?.IsSuperAdmin == true;
        var result = await handler.HandleAsync(new ChangeUserRoleCommand(id, request?.RoleId, UserIdOf(http.User), actorIsSuperAdmin), cancellationToken);
        if (result.IsSuccess)
        {
            return Results.NoContent();
        }

        var error = result.Errors[0];
        if (error == UserErrors.NotFound)
        {
            return ProblemResponses.NotFound(UserErrors.NotFound.Message);
        }

        if (error == UserErrors.Forbidden)
        {
            return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: PanelForbiddenResultHandler.Title);
        }

        return error.Field is not null
            ? ProblemResponses.Validation(result.Errors, "Rol değiştirilemedi.")
            : Results.Problem(statusCode: StatusCodes.Status409Conflict, title: error.Message);
    }

    private static async Task<IResult> SetActiveAsync(Guid id, bool active, HttpContext http, SetUserActiveHandler handler, CancellationToken cancellationToken)
    {
        var actorIsSuperAdmin = http.PanelSession()?.IsSuperAdmin == true;
        var result = await handler.HandleAsync(new SetUserActiveCommand(id, active, UserIdOf(http.User), actorIsSuperAdmin), cancellationToken);
        if (result.IsSuccess)
        {
            return Results.NoContent();
        }

        if (result.Errors.Contains(UserErrors.NotFound))
        {
            return ProblemResponses.NotFound(UserErrors.NotFound.Message);
        }

        // Spec 0022, R-10: Süper Admin'i yalnızca Süper Admin değiştirir; son aktif Süper Admin 409 alır.
        return result.Errors.Contains(UserErrors.Forbidden)
            ? Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: PanelForbiddenResultHandler.Title)
            : Results.Problem(statusCode: StatusCodes.Status409Conflict, title: result.Errors[0].Message);
    }

    /// <summary>Kendi bilgisi: rol, Süper Admin olup olmadığı ve etkin yetki kodları (Spec 0022, R-9).</summary>
    private static async Task<IResult> MeAsync(ClaimsPrincipal user, CurrentUserHandler handler, CancellationToken cancellationToken) =>
        await handler.HandleAsync(UserIdOf(user), cancellationToken) is { } me
            ? Results.Ok(new
            {
                id = me.Id,
                userName = me.UserName,
                displayName = me.DisplayName,
                role = new { name = me.RoleName, isSuperAdmin = me.IsSuperAdmin },
                permissions = me.Permissions,
            })
            : ProblemResponses.NotFound(UserErrors.NotFound.Message);

    /// <summary>Damga yenilenir; bu oturumun yeni token'ı döner, diğer oturumlar düşer (Spec 0004, R-9).</summary>
    private static async Task<IResult> ChangePasswordAsync(ChangePasswordRequest? request, ClaimsPrincipal user, ChangePasswordHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(
            new ChangePasswordCommand(UserIdOf(user), SessionExpiresAtOf(user), request?.CurrentPassword, request?.NewPassword),
            cancellationToken);
        return result.IsSuccess
            ? Results.Ok(new { token = result.Value.Token, expiresAt = result.Value.ExpiresAt })
            : ProblemResponses.Validation(result.Errors, "Şifre değiştirilemedi.");
    }

    /// <summary>Panel politikası geçildiyse kimlik oturum doğrulamasında zaten denetlenmiştir.</summary>
    internal static Guid UserIdOf(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue("sub")!);

    /// <summary>Doğrulanmış token'ın `exp` değeri: şifre değişikliği oturumu uzatmaz (R-10, review 1, F-02).</summary>
    private static DateTimeOffset SessionExpiresAtOf(ClaimsPrincipal user) =>
        DateTimeOffset.FromUnixTimeSeconds(long.Parse(user.FindFirstValue("exp")!, CultureInfo.InvariantCulture));
}
