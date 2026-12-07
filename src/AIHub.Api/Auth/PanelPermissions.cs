using AIHub.Application.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace AIHub.Api.Auth;

/// <summary>Endpoint'in istediği yetki (Spec 0022, R-6; ADR 0005).</summary>
internal sealed record PermissionMetadata(string Code);

/// <summary>Endpoint yalnızca giriş ister: kendi bilgisi, kendi şifresi (Spec 0022, R-6, R-7).</summary>
internal sealed class PanelOnlyMetadata
{
    public static readonly PanelOnlyMetadata Instance = new();
}

/// <summary>
/// Endpoint yalnızca Süper Admin'e açıktır: rolleri okumak ve yönetmek, kullanıcıya rol atamak (Spec 0023, R-8). Yetki
/// listesinde bir kod değildir; "Tam yetki" dahil hiçbir özel rol bunu taşıyamaz (plan 0023, risk 1).
/// </summary>
internal sealed class SuperAdminOnlyMetadata
{
    public static readonly SuperAdminOnlyMetadata Instance = new();
}

internal static class PanelPermissionExtensions
{
    /// <summary>Endpoint'i bir yetkiye bağlar; yetkisi olmayan panel kullanıcısı 403 alır.</summary>
    /// <remarks>
    /// Panel politikasını da ekler: endpoint bir panel grubunun dışında tanımlansa bile panel oturumu ve yetki ister.
    /// Yalnızca metadata yetmezdi; fallback politikası ApiKey şemasıyla doğrular (review 1, F-1). Grup politikayı zaten
    /// veriyorsa aynı politika ikinci kez eklenir, sonuç değişmez.
    /// </remarks>
    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, string code)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new PermissionMetadata(code)).RequireAuthorization(AuthSchemes.PanelPolicy);

    /// <summary>Endpoint'i yalnızca Süper Admin'e açar (Spec 0023, R-8); panel politikasını da ekler (0022 review 1, F-1).</summary>
    public static TBuilder RequireSuperAdmin<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(SuperAdminOnlyMetadata.Instance).RequireAuthorization(AuthSchemes.PanelPolicy);

    /// <summary>Endpoint'i "yalnızca giriş" olarak işaretler (R-7): bağlanmamış endpoint ile karıştırılmasın diye açıkça.</summary>
    public static TBuilder AllowAnyPanelUser<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(PanelOnlyMetadata.Instance).RequireAuthorization(AuthSchemes.PanelPolicy);

    /// <summary>Bu istekte doğrulanmış panel oturumu (rol ve yetkiler); token doğrulamasında doldurulur.</summary>
    public static PanelSession? PanelSession(this HttpContext context) =>
        context.Items.TryGetValue(PanelSessionKey, out var value) ? value as PanelSession : null;

    public const string PanelSessionKey = "panel.session";
}

/// <summary>
/// Panel politikasının yetki gereksinimi. Varsayılan ret: endpoint ne bir yetkiye bağlı ne "yalnızca giriş" olarak
/// işaretliyse istek reddedilir (R-7). Unutulan bir endpoint çalışma anında da korumasız kalmaz.
/// </summary>
internal sealed class PanelPermissionRequirement : IAuthorizationRequirement
{
    public static readonly PanelPermissionRequirement Instance = new();
}

internal sealed class PanelPermissionHandler : AuthorizationHandler<PanelPermissionRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PanelPermissionRequirement requirement)
    {
        if (context.Resource is not HttpContext http || http.PanelSession() is not { } session)
        {
            return Task.CompletedTask;
        }

        var endpoint = http.GetEndpoint();
        if (endpoint?.Metadata.GetMetadata<PanelOnlyMetadata>() is not null)
        {
            context.Succeed(requirement);
        }
        else if (endpoint?.Metadata.GetMetadata<SuperAdminOnlyMetadata>() is not null)
        {
            // Spec 0023, R-8: yalnızca Süper Admin. Rol bir sonraki istekte değerlendirilir (0022 R-8).
            if (session.IsSuperAdmin)
            {
                context.Succeed(requirement);
            }
        }
        else if (endpoint?.Metadata.GetMetadata<PermissionMetadata>() is { } required && session.Has(required.Code))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// Yetkisiz panel isteğine sabit 403 yanıtı (E-2): "Bu işlem için yetkiniz yok." Hangi yetkinin eksik olduğu yanıta değil
/// yalnızca süreç loguna yazılır. Öteki durumlar (401, ingestion) varsayılan davranışla işlenir.
/// </summary>
internal sealed class PanelForbiddenResultHandler(ILogger<PanelForbiddenResultHandler> logger) : IAuthorizationMiddlewareResultHandler
{
    public const string Title = "Bu işlem için yetkiniz yok.";

    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Forbidden && context.PanelSession() is { } session)
        {
            var endpoint = context.GetEndpoint();
            var required = endpoint?.Metadata.GetMetadata<PermissionMetadata>()?.Code
                ?? (endpoint?.Metadata.GetMetadata<SuperAdminOnlyMetadata>() is not null ? "(yalnızca Süper Admin)" : "(eşlenmemiş endpoint)");
            logger.LogWarning("Panel isteği reddedildi: {Method} {Path} için {Permission} yetkisi yok (kullanıcı {UserId}, rol {Role}).",
                context.Request.Method, context.Request.Path, required, session.UserId, session.RoleName);

            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails = { Status = StatusCodes.Status403Forbidden, Title = Title },
            });
            return;
        }

        await _default.HandleAsync(next, context, policy, authorizeResult);
    }
}
