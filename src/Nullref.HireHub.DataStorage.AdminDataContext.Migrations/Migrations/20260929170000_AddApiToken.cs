using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nullref.HireHub.DataStorage.AdminDataContext.Migrations.Migrations;

[DbContext(typeof(AdminMigrationContext))]
[Migration("20260929170000_AddApiToken")]
public partial class AddApiToken : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "api_token",
            schema: "admin",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "hirehub_ci"),
                description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "hirehub_ci"),
                token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, collation: "hirehub_ci"),
                expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                last_used_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                created_by_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_api_token", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_api_token_tenant_id",
            schema: "admin",
            table: "api_token",
            column: "tenant_id");

        migrationBuilder.CreateIndex(
            name: "ix_api_token_token_hash",
            schema: "admin",
            table: "api_token",
            column: "token_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ApiToken_Id",
            schema: "admin",
            table: "api_token",
            column: "id");
    }
}
