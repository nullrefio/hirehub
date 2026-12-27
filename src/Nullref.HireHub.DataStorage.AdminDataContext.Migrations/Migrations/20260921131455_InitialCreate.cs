using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nullref.HireHub.DataStorage.AdminDataContext.Migrations.Migrations;

[DbContext(typeof(AdminMigrationContext))]
[Migration("20260921131455_InitialCreate")]
public partial class InitialCreate : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "__data_migration",
            schema: "admin",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                run_id = table.Column<Guid>(type: "uuid", nullable: false),
                migration_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false, collation: "hirehub_ci"),
                applied_date = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                elapsed = table.Column<int>(type: "integer", nullable: false),
                is_complete = table.Column<bool>(type: "boolean", nullable: false),
                description = table.Column<string>(type: "text", nullable: true, collation: "hirehub_ci"),
                run_always = table.Column<bool>(type: "boolean", nullable: false),
                error = table.Column<string>(type: "text", nullable: true, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk___data_migration", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "tenant",
            schema: "admin",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "hirehub_ci"),
                slug = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false, collation: "hirehub_ci"),
                is_created = table.Column<bool>(type: "boolean", nullable: false),
                has_creation_error = table.Column<bool>(type: "boolean", nullable: false),
                creation_error_reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_tenant", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "user_mapping",
            schema: "admin",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                email = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_user_mapping", x => x.user_id);
            });

        migrationBuilder.CreateIndex(
            name: "ix___data_migration_migration_name",
            schema: "admin",
            table: "__data_migration",
            column: "migration_name");

        migrationBuilder.CreateIndex(
            name: "IX_Migration_Id",
            schema: "admin",
            table: "__data_migration",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "IX_Tenant_Id",
            schema: "admin",
            table: "tenant",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_tenant_name",
            schema: "admin",
            table: "tenant",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_tenant_slug",
            schema: "admin",
            table: "tenant",
            column: "slug",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_user_mapping_email",
            schema: "admin",
            table: "user_mapping",
            column: "email",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_user_mapping_tenant_id",
            schema: "admin",
            table: "user_mapping",
            column: "tenant_id");

        migrationBuilder.CreateIndex(
            name: "IX_UserMapping_UserId",
            schema: "admin",
            table: "user_mapping",
            column: "user_id");
    }
}
