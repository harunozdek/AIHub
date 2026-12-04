using AIHub.Api.Auth;
using AIHub.Application.Abstractions;
using AIHub.Application.Dashboard;
using AIHub.Application.Logs;
using AIHub.Domain.Users;

namespace AIHub.Api.Panel;

/// <summary>
/// Panelin salt okunur yüzeyi (Spec 0002). Yalnızca panel oturum token'ıyla (ADR 0002) erişilir; servis API
/// anahtarı burada geçmez (R-1). Yanıtlar önbelleğe alınmaz: çıkıştan sonra log içeriği tarayıcıda kalmaz.
/// </summary>
internal static class PanelEndpoints
{
    public static IEndpointRouteBuilder MapPanelEndpoints(this IEndpointRouteBuilder app)
    {
        var panel = app.MapGroup("/api/panel")
            .RequireAuthorization(AuthSchemes.PanelPolicy)
            .AddEndpointFilter(async (context, next) =>
            {
                context.HttpContext.Response.Headers.CacheControl = "no-store";
                return await next(context);
            });

        // Spec 0022, R-6: endpoint ↔ yetki eşlemesi. Servis listesini yalnızca Loglar ekranı kullanır.
        panel.MapGet("/logs", ListAsync).RequirePermission(Permissions.LogsView);
        panel.MapGet("/logs/{id}", GetAsync).RequirePermission(Permissions.LogsView);
        panel.MapGet("/services", ListServicesAsync).RequirePermission(Permissions.LogsView);
        panel.MapGet("/dashboard", DashboardAsync).RequirePermission(Permissions.DashboardView);
        return app;
    }

    /// <summary>
    /// Seçilen pencerenin log özeti (Spec 0006 R-2 … R-5; Spec 0011): <c>window</c> (yoksa son 24 saat) ya da
    /// <c>from</c>/<c>to</c>. Tanımsız pencere veya geçersiz aralık 400 (plan 0011, risk 4); depo okunamazsa 503 (R-9).
    /// </summary>
    private static async Task<IResult> DashboardAsync(HttpContext context, DashboardHandler handler, CancellationToken cancellationToken)
    {
        var query = PanelQueryParser.ParseDashboard(context.Request.Query);
        if (!query.IsSuccess)
        {
            return ProblemResponses.Validation(query.Errors, "Sorgu doğrulanamadı.");
        }

        var summary = await handler.HandleAsync(query.Value, cancellationToken);
        if (summary.IsSuccess)
        {
            return Results.Ok(DashboardResponse.Create(summary.Value));
        }

        return summary.Errors.Contains(LogQueryErrors.StoreUnavailable)
            ? ProblemResponses.RetryLater(context, LogQueryErrors.StoreUnavailable)
            : ProblemResponses.Validation(summary.Errors, "Sorgu doğrulanamadı.");
    }

    private static async Task<IResult> ListAsync(HttpContext context, LogListHandler handler, CancellationToken cancellationToken)
    {
        var query = PanelQueryParser.Parse(context.Request.Query);
        if (!query.IsSuccess)
        {
            return ProblemResponses.Validation(query.Errors, "Sorgu doğrulanamadı.");
        }

        var page = await handler.HandleAsync(query.Value, cancellationToken);
        if (page.IsSuccess)
        {
            return Results.Ok(LogPageResponse.Create(page.Value));
        }

        return page.Errors.Contains(LogQueryErrors.StoreUnavailable)
            ? ProblemResponses.RetryLater(context, LogQueryErrors.StoreUnavailable)
            : ProblemResponses.Validation(page.Errors, "Sorgu doğrulanamadı.");
    }

    // Bozuk kimlik ile var olmayan kimlik dışarıdan ayırt edilmez: ikisi de 404 (Spec 0002, AC-9).
    private static async Task<IResult> GetAsync(string id, HttpContext context, ILogEntryReader reader, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(id, out var logId))
        {
            return ProblemResponses.NotFound("Kayıt bulunamadı.");
        }

        var entry = await reader.FindAsync(logId, cancellationToken);
        if (!entry.IsSuccess)
        {
            return ProblemResponses.RetryLater(context, LogQueryErrors.StoreUnavailable);
        }

        return entry.Value is { } found
            ? Results.Ok(LogDetailResponse.From(found))
            : ProblemResponses.NotFound("Kayıt bulunamadı.");
    }

    private static async Task<IResult> ListServicesAsync(HttpContext context, ILogEntryReader reader, CancellationToken cancellationToken)
    {
        var services = await reader.ListServiceNamesAsync(cancellationToken);
        return services.IsSuccess
            ? Results.Ok(new ServiceListResponse(services.Value))
            : ProblemResponses.RetryLater(context, LogQueryErrors.StoreUnavailable);
    }
}
