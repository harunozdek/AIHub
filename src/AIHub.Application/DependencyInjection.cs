using AIHub.Application.Abstractions;
using AIHub.Application.Dashboard;
using AIHub.Application.Ingestion;
using AIHub.Application.Logs;
using AIHub.Application.LogSources;
using AIHub.Application.Monitoring;
using AIHub.Application.Roles;
using AIHub.Application.Users;
using Microsoft.Extensions.DependencyInjection;

namespace AIHub.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<IngestLogHandler>();
        services.AddScoped<PersistLogHandler>();
        services.AddScoped<LogListHandler>();
        services.AddScoped<DashboardHandler>();
        services.AddScoped<LoginHandler>();
        services.AddScoped<CreateUserHandler>();
        services.AddScoped<SetUserActiveHandler>();
        services.AddScoped<ChangePasswordHandler>();
        services.AddScoped<ListUsersHandler>();
        services.AddScoped<BootstrapAdminHandler>();
        services.AddScoped<PanelSessionValidator>();
        services.AddScoped<CurrentUserHandler>();
        services.AddScoped<ChangeUserRoleHandler>();
        services.AddScoped<ListRolesHandler>();
        services.AddScoped<SaveRoleHandler>();
        services.AddScoped<DeleteRoleHandler>();
        services.AddScoped<AddMonitoredAppHandler>();
        services.AddScoped<RegisterSelfMonitoringHandler>();
        services.AddScoped<UpdateMonitoredAppHandler>();
        services.AddScoped<RemoveMonitoredAppHandler>();
        services.AddScoped<ListMonitoredAppsHandler>();
        services.AddScoped<RunHealthChecksHandler>();
        services.AddScoped<AddLogSourceHandler>();
        services.AddScoped<ListLogSourcesHandler>();
        services.AddScoped<RegenerateLogSourceKeyHandler>();
        services.AddScoped<RevokeLogSourceKeyHandler>();
        // Spec 0018: kullanım tamponu süreç başına tektir; kabul yanıtı yalnızca buna yazar.
        services.AddSingleton<KeyUsageBuffer>();
        services.AddSingleton<IKeyUsageRecorder>(sp => sp.GetRequiredService<KeyUsageBuffer>());
        services.AddScoped<FlushKeyUsageHandler>();
        return services;
    }
}
