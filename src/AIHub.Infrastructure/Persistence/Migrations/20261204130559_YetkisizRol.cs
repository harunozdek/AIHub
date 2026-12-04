using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AIHub.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Spec 0023, R-1: sabit "Yetkisiz" rolü (hiçbir yetki yok). Mevcut kullanıcıların rolü değişmez; rolün başlangıçta
    /// kullanıcısı yoktur. Kimlik <c>Role.NoAccessId</c> ile aynıdır.
    /// </summary>
    public partial class YetkisizRol : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                INSERT INTO roles (id, name, normalized_name, is_super_admin, permissions, created_at) VALUES
                    ('00000000-0000-7000-8000-000000000003', 'Yetkisiz', 'YETKISIZ', false, ARRAY[]::text[], now());
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM roles WHERE id = '00000000-0000-7000-8000-000000000003';");
        }
    }
}
