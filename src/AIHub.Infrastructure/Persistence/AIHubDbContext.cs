using AIHub.Domain.Logs;
using AIHub.Domain.LogSources;
using AIHub.Domain.Monitoring;
using AIHub.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace AIHub.Infrastructure.Persistence;

public sealed class AIHubDbContext(DbContextOptions<AIHubDbContext> options) : DbContext(options)
{
    public DbSet<LogEntry> LogEntries => Set<LogEntry>();

    public DbSet<ServiceApiKey> ServiceApiKeys => Set<ServiceApiKey>();

    public DbSet<User> Users => Set<User>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<MonitoredApp> MonitoredApps => Set<MonitoredApp>();

    public DbSet<SelfMonitoringRegistration> SelfMonitoringRegistrations => Set<SelfMonitoringRegistration>();

    public DbSet<LogSource> LogSources => Set<LogSource>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AIHubDbContext).Assembly);
}
