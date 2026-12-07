using AIHub.Api.Auth;
using AIHub.Application.Roles;
using AIHub.Domain.Common;
using AIHub.Domain.Users;

namespace AIHub.Api.Roles;

/// <summary>
/// Rol yönetimi (Spec 0023, R-2…R-4, R-8). Bütün uçlar yalnızca Süper Admin'e açıktır; öteki kullanıcılar 0022'nin sabit
/// 403'ünü alır. Yanıtlar önbelleğe alınmaz. Hata eşlemesi (plan 0023, risk 6): alan hataları 400, sabit rol ve kullanıcısı
/// olan rol 409 (sebep başlıkta), bulunamayan rol 404.
/// </summary>
internal static class RoleEndpoints
{
    public sealed record SaveRequest(string? Name, string[]? Permissions);

    public static IEndpointRouteBuilder MapRoleEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/roles")
            .RequireAuthorization(AuthSchemes.PanelPolicy)
            .AddEndpointFilter(async (context, next) =>
            {
                context.HttpContext.Response.Headers.CacheControl = "no-store";
                return await next(context);
            });

        group.MapGet("/", ListAsync).RequireSuperAdmin();
        group.MapPost("/", CreateAsync).RequireSuperAdmin();
        group.MapPut("/{id:guid}", UpdateAsync).RequireSuperAdmin();
        group.MapDelete("/{id:guid}", DeleteAsync).RequireSuperAdmin();
        return app;
    }

    /// <summary>Roller ve yetki listesi: panel onay kutularını bu listeden çizer (yetki listesinin tek kaynağı backend).</summary>
    private static async Task<IResult> ListAsync(ListRolesHandler handler, CancellationToken cancellationToken) =>
        Results.Ok(new
        {
            roles = await handler.HandleAsync(cancellationToken),
            permissions = Permissions.All.Select(p => new
            {
                code = p.Code,
                screen = p.Screen,
                kind = p.Kind == PermissionKind.Manage ? "manage" : "view",
                name = p.Name,
            }),
        });

    private static async Task<IResult> CreateAsync(SaveRequest? request, SaveRoleHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new SaveRoleCommand(null, request?.Name, request?.Permissions), cancellationToken);
        return result.IsSuccess
            ? Results.Created($"/api/roles/{result.Value}", new { id = result.Value })
            : Failure(result.Errors, "Rol eklenemedi.");
    }

    private static async Task<IResult> UpdateAsync(Guid id, SaveRequest? request, SaveRoleHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new SaveRoleCommand(id, request?.Name, request?.Permissions), cancellationToken);
        return result.IsSuccess ? Results.NoContent() : Failure(result.Errors, "Rol kaydedilemedi.");
    }

    private static async Task<IResult> DeleteAsync(Guid id, DeleteRoleHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(id, cancellationToken);
        return result.IsSuccess ? Results.NoContent() : Failure(result.Errors, "Rol silinemedi.");
    }

    private static IResult Failure(IReadOnlyList<Error> errors, string validationTitle)
    {
        if (errors.Contains(RoleErrors.NotFound))
        {
            return ProblemResponses.NotFound(RoleErrors.NotFound.Message);
        }

        // Alanı olan hatalar (ad, yetki seçimi, kullanılan ad) doğrulama hatasıdır; ötekiler (sabit rol, kullanıcısı olan rol)
        // isteğin kendisinin değil durumun hatasıdır.
        return errors.All(e => e.Field is not null)
            ? ProblemResponses.Validation(errors, validationTitle)
            : Results.Problem(statusCode: StatusCodes.Status409Conflict, title: errors[0].Message);
    }
}
