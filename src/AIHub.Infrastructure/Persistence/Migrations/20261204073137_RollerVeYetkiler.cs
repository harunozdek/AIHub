using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AIHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RollerVeYetkiler : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Spec 0022, R-4 (geçiş): roller eklenir, kolon boş olabilir olarak eklenir, mevcut kullanıcılar rollerine
            // alınır, sonra kolon zorunlu yapılır. Yetki kodları bu migration'ın yazıldığı andaki listedir; kodda liste
            // sonradan değişse de geçişin sonucu değişmez.
            migrationBuilder.CreateTable(
                name: "roles",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    is_super_admin = table.Column<bool>(type: "boolean", nullable: false),
                    permissions = table.Column<List<string>>(type: "text[]", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_roles", x => x.id);
                });

            migrationBuilder.Sql(
                """
                INSERT INTO roles (id, name, normalized_name, is_super_admin, permissions, created_at) VALUES
                    ('00000000-0000-7000-8000-000000000001', 'Süper Admin', 'SÜPER ADMIN', true, ARRAY[]::text[], now()),
                    ('00000000-0000-7000-8000-000000000002', 'Tam yetki', 'TAM YETKI', false,
                     ARRAY['dashboard.view', 'logs.view', 'monitored-apps.view', 'monitored-apps.manage',
                           'log-sources.view', 'log-sources.manage', 'users.view', 'users.manage']::text[], now());
                """);

            migrationBuilder.AddColumn<Guid>(
                name: "role_id",
                table: "users",
                type: "uuid",
                nullable: true);

            // İlk oluşturulan aktif kullanıcı Süper Admin olur; hiç aktif kullanıcı yoksa ilk oluşturulan kullanıcı
            // (E-1). Öteki bütün kullanıcılar "Tam yetki" rolüne alınır: bugünkü erişimleri değişmez (C-5).
            migrationBuilder.Sql(
                """
                UPDATE users SET role_id = '00000000-0000-7000-8000-000000000002';
                UPDATE users SET role_id = '00000000-0000-7000-8000-000000000001'
                WHERE id = (SELECT id FROM users ORDER BY is_active DESC, created_at, id LIMIT 1);
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "role_id",
                table: "users",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_users_role_id",
                table: "users",
                column: "role_id");

            migrationBuilder.CreateIndex(
                name: "ux_roles_normalized_name",
                table: "roles",
                column: "normalized_name",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_users_role_id",
                table: "users",
                column: "role_id",
                principalTable: "roles",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_users_role_id",
                table: "users");

            migrationBuilder.DropTable(
                name: "roles");

            migrationBuilder.DropIndex(
                name: "ix_users_role_id",
                table: "users");

            migrationBuilder.DropColumn(
                name: "role_id",
                table: "users");
        }
    }
}
