using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AIHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IlkBaglantiVeSonAlinma : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "first_used_at",
                table: "service_api_keys",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_log_received_at",
                table: "log_sources",
                type: "timestamp with time zone",
                nullable: true);

            // Spec 0018, R-1 ve R-2 (plan 0018 risk 2): bu spec'ten önce kullanılmış anahtarlar için geriye dönük
            // bağlantı kaydı yazılmaz. Bugüne kadar kullanım kaydedilmediği için ad üzerinden çıkarılır: adının
            // log_entries'te anahtarın oluşturulmasından sonra kaydı olan aktif anahtar "kullanılmış" sayılır (ilk kullanım = o
            // tarihten sonraki en eski kayıt). Yenilenmiş ama hiç kullanılmamış anahtar, eski anahtarın logları yüzünden
            // kullanılmış sayılmaz (0018 review 1 F-3).
            // Her kaynağın son log alınması = adın en yeni kaydı. İkisi de ix_log_entries_service_name_received_at
            // ile ad başına tek indeks okumasıdır. Sınırlar: aynı adın iki aktif anahtarı varsa ikisi de kullanılmış
            // sayılır; retention'la silinmiş geçmiş bilinemez.
            migrationBuilder.Sql("""
                UPDATE service_api_keys k
                SET first_used_at = (
                    SELECT min(e.received_at) FROM log_entries e
                    WHERE e.service_name = k.service_name AND e.received_at >= k.created_at)
                WHERE k.revoked_at IS NULL;

                UPDATE log_sources s
                SET last_log_received_at = (SELECT max(e.received_at) FROM log_entries e WHERE e.service_name = s.service_name);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "first_used_at",
                table: "service_api_keys");

            migrationBuilder.DropColumn(
                name: "last_log_received_at",
                table: "log_sources");
        }
    }
}
