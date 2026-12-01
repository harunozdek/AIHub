using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AIHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LogKaynaklari : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "log_sources",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    key_action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    key_action_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    key_action_by = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_log_sources", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_service_api_keys_service_name",
                table: "service_api_keys",
                column: "service_name");

            migrationBuilder.CreateIndex(
                name: "ux_log_sources_service_name",
                table: "log_sources",
                column: "service_name",
                unique: true);

            // Spec 0017, R-5 (E-1): bu spec'ten önce elle oluşturulmuş anahtarların ServiceName'leri bir kez log kaynağı
            // olur. Ekleyen ve son işlemi yapan "Sistem"dir (SystemActor.Id = boş GUID). Aktif anahtarı varsa son işlem
            // en yeni anahtarın üretimi, yoksa en son iptaldir. Kimlik GUID v7 biçimindedir (zaman + rastgele;
            // docs/conventions.md). 200 karakteri aşan adlar ve AIHub'ın kendi adları (`AIHub.Api`, `AIHub.Panel`; E-2)
            // kaynak kuralına uymadığı için aktarılmaz; anahtarları çalışmaya devam eder. Adlar kırpılmadan aktarılır: başında
            // ya da sonunda boşluk olan eski bir ad olduğu gibi kaynak olur (kabul edildi, 0017 review 1 F-3).
            migrationBuilder.Sql("""
                INSERT INTO log_sources (id, service_name, created_at, created_by, key_action, key_action_at, key_action_by)
                SELECT
                    (lpad(to_hex((extract(epoch FROM g.ilk) * 1000)::bigint), 12, '0')
                        || '7' || substr(md5(random()::text), 1, 3)
                        || '8' || substr(md5(random()::text), 1, 15))::uuid,
                    g.service_name,
                    g.ilk,
                    '00000000-0000-0000-0000-000000000000',
                    CASE WHEN g.aktif THEN 'Generated' ELSE 'Revoked' END,
                    CASE WHEN g.aktif THEN g.son_uretim ELSE g.son_iptal END,
                    '00000000-0000-0000-0000-000000000000'
                FROM (
                    SELECT service_name,
                           min(created_at) AS ilk,
                           max(created_at) AS son_uretim,
                           max(revoked_at) AS son_iptal,
                           bool_or(revoked_at IS NULL) AS aktif
                    FROM service_api_keys
                    WHERE char_length(service_name) <= 200 AND service_name NOT IN ('AIHub.Api', 'AIHub.Panel')
                    GROUP BY service_name
                ) g;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "log_sources");

            migrationBuilder.DropIndex(
                name: "ix_service_api_keys_service_name",
                table: "service_api_keys");
        }
    }
}
