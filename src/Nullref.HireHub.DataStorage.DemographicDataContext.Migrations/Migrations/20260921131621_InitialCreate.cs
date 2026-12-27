using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nullref.HireHub.DataStorage.DemographicDataContext.Migrations.Migrations;

[DbContext(typeof(DemographicMigrationContext))]
[Migration("20260921131621_InitialCreate")]
public partial class InitialCreate : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "__data_migration",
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
            name: "candidate_demographic",
            columns: table => new
            {
                candidate_id = table.Column<Guid>(type: "uuid", nullable: false),
                responses_json = table.Column<string>(type: "jsonb", nullable: true),
                response_state = table.Column<int>(type: "integer", nullable: false),
                form_version = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                collected_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_candidate_demographic", x => x.candidate_id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Migration_Id",
            table: "__data_migration",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "IX_CandidateDemographic_CandidateId",
            table: "candidate_demographic",
            column: "candidate_id");
    }
}
