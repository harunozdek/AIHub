using AIHub.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AIHub.Infrastructure.Persistence.Configurations;

/// <summary>
/// Roller (Spec 0022; ADR 0005). Yetkiler kod listesi olarak <c>text[]</c> kolonda tutulur (plan 0022, risk 1): liste
/// küçük ve kodda sabittir; rol her istekte tek satır olarak okunur.
/// </summary>
internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public const int NameMaxLength = 100;

    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("roles");
        builder.HasKey(r => r.Id);

        builder.Property(r => r.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(r => r.Name).HasColumnName("name").HasMaxLength(NameMaxLength).IsRequired();
        builder.Property(r => r.NormalizedName).HasColumnName("normalized_name").HasMaxLength(NameMaxLength).IsRequired();
        builder.Property(r => r.IsSuperAdmin).HasColumnName("is_super_admin").IsRequired();
        builder.Property(r => r.Permissions).HasColumnName("permissions").HasColumnType("text[]").IsRequired();
        builder.Property(r => r.CreatedAt).HasColumnName("created_at").IsRequired();

        builder.HasIndex(r => r.NormalizedName).IsUnique().HasDatabaseName("ux_roles_normalized_name");
    }
}
