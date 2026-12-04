using System.Security.Claims;
using AIHub.Api.Auth;
using AIHub.Application.LogSources;
using AIHub.Domain.Users;

namespace AIHub.Api.LogSources;

/// <summary>
/// Log kaynakları ve API anahtarları (Spec 0017). Panel oturumu ister; servis API anahtarı bu grupta 401 alır
/// (R-7). Yanıtlar önbelleğe alınmaz: ham anahtar yalnızca ekleme ve yenileme yanıtında, bir kez taşınır (R-2).
/// Kaynak, adres sorunu çıkarmasın diye ServiceName ile değil kimliğiyle seçilir (plan 0017, risk 5).
/// </summary>
internal static class LogSourceEndpoints
{
    public sealed record AddRequest(string? ServiceName);

    public static IEndpointRouteBuilder MapLogSourceEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/log-sources")
            .RequireAuthorization(AuthSchemes.PanelPolicy)
            .AddEndpointFilter(async (context, next) =>
            {
                context.HttpContext.Response.Headers.CacheControl = "no-store";
                return await next(context);
            });

        // Spec 0022, R-6: okuma Görüntüle; ekleme, anahtar yenileme ve iptali Yönet ister.
        group.MapGet("/", ListAsync).RequirePermission(Permissions.LogSourcesView);
        group.MapPost("/", AddAsync).RequirePermission(Permissions.LogSourcesManage);
        group.MapPost("/{id:guid}/key", RegenerateAsync).RequirePermission(Permissions.LogSourcesManage);
        group.MapDelete("/{id:guid}/key", RevokeAsync).RequirePermission(Permissions.LogSourcesManage);
        return app;
    }

    private static async Task<IResult> ListAsync(ListLogSourcesHandler handler, CancellationToken cancellationToken) =>
        Results.Ok((await handler.HandleAsync(cancellationToken)).Select(LogSourceResponse.From));

    private static async Task<IResult> AddAsync(AddRequest? request, ClaimsPrincipal user, AddLogSourceHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new AddLogSourceCommand(request?.ServiceName, AuthEndpoints.UserIdOf(user)), cancellationToken);
        return result.IsSuccess
            ? Results.Created($"/api/log-sources/{result.Value.Id}", IssuedKeyResponse.From(result.Value))
            : ProblemResponses.Validation(result.Errors, "Log kaynağı eklenemedi.");
    }

    private static async Task<IResult> RegenerateAsync(Guid id, ClaimsPrincipal user, RegenerateLogSourceKeyHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new RegenerateLogSourceKeyCommand(id, AuthEndpoints.UserIdOf(user)), cancellationToken);
        return result.IsSuccess
            ? Results.Ok(IssuedKeyResponse.From(result.Value))
            : ProblemResponses.NotFound(LogSourceErrors.NotFound.Message);
    }

    private static async Task<IResult> RevokeAsync(Guid id, ClaimsPrincipal user, RevokeLogSourceKeyHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new RevokeLogSourceKeyCommand(id, AuthEndpoints.UserIdOf(user)), cancellationToken);
        return result.IsSuccess ? Results.NoContent() : ProblemResponses.NotFound(LogSourceErrors.NotFound.Message);
    }
}

/// <summary>
/// Dışa açık sözleşme: anahtar işlemi metin olarak, zamanlar UTC. Anahtar alanı yoktur. <c>lastLogReceivedAt</c>
/// hiç log gelmediyse <c>null</c>dır (Spec 0018, R-2).
/// </summary>
internal sealed record LogSourceResponse(
    Guid Id,
    string ServiceName,
    bool HasActiveKey,
    DateTimeOffset CreatedAt,
    string? CreatedBy,
    string KeyAction,
    DateTimeOffset KeyActionAt,
    string? KeyActionBy,
    DateTimeOffset? LastLogReceivedAt)
{
    public static LogSourceResponse From(LogSourceSummary s) => new(
        s.Id,
        s.ServiceName,
        s.HasActiveKey,
        s.CreatedAt.ToUniversalTime(),
        s.CreatedBy,
        s.KeyAction.ToString(),
        s.KeyActionAt.ToUniversalTime(),
        s.KeyActionBy,
        s.LastLogReceivedAt?.ToUniversalTime());
}

/// <summary>Ekleme ve yenileme yanıtı: ham anahtar burada, yalnızca bir kez.</summary>
internal sealed record IssuedKeyResponse(Guid Id, string ServiceName, string ApiKey)
{
    public static IssuedKeyResponse From(IssuedLogSourceKey k) => new(k.Id, k.ServiceName, k.ApiKey);

    public override string ToString() => $"IssuedKeyResponse {{ Id = {Id}, ServiceName = {ServiceName}, ApiKey = *** }}";
}
