using AIHub.Domain.Logs;
using AIHub.Domain.LogSources;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AIHub.Infrastructure.Persistence.Configurations;

internal sealed class LogSourceConfiguration : IEntityTypeConfiguration<LogSource>
{
    public void Configure(EntityTypeBuilder<LogSource> builder)
    {
        builder.ToTable("log_sources");
        builder.HasKey(s => s.Id);

        builder.Property(s => s.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(s => s.ServiceName).HasColumnName("service_name").HasMaxLength(ServiceNamePolicy.MaxLength).IsRequired();
        builder.Property(s => s.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(s => s.CreatedBy).HasColumnName("created_by").IsRequired();
        builder.Property(s => s.KeyAction).HasColumnName("key_action").HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(s => s.KeyActionAt).HasColumnName("key_action_at").IsRequired();
        builder.Property(s => s.KeyActionBy).HasColumnName("key_action_by").IsRequired();
        builder.Property(s => s.LastLogReceivedAt).HasColumnName("last_log_received_at");

        // Bir ServiceName en fazla bir kez log kaynağıdır; karşılaştırma log kayıtlarındaki gibi birebirdir (Spec 0017, R-1).
        builder.HasIndex(s => s.ServiceName).IsUnique().HasDatabaseName("ux_log_sources_service_name");
    }
}
