using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nullref.HireHub.DataStorage.TenantDataContext.Migrations.Migrations;

[DbContext(typeof(TenantMigrationContext))]
[Migration("20261003100000_AddAssignments")]
public partial class AddAssignments : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "assignment",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                candidate_id = table.Column<Guid>(type: "uuid", nullable: false),
                job_id = table.Column<Guid>(type: "uuid", nullable: false),
                facility = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true, collation: "hirehub_ci"),
                shift = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "hirehub_ci"),
                start_date = table.Column<DateOnly>(type: "date", nullable: false),
                end_date = table.Column<DateOnly>(type: "date", nullable: false),
                status = table.Column<int>(type: "integer", nullable: true),
                planned_end_date = table.Column<DateOnly>(type: "date", nullable: true),
                end_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "hirehub_ci"),
                guaranteed_hours_per_week = table.Column<decimal>(type: "numeric", nullable: true),
                pay_rate = table.Column<decimal>(type: "numeric", nullable: true),
                bill_rate = table.Column<decimal>(type: "numeric", nullable: true),
                rate_period = table.Column<int>(type: "integer", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_assignment", x => x.id);
                table.ForeignKey(
                    name: "fk_assignment_candidate_candidate_id",
                    column: x => x.candidate_id,
                    principalTable: "candidate",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_assignment_job_job_id",
                    column: x => x.job_id,
                    principalTable: "job",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_assignment_ticket_ticket_id",
                    column: x => x.ticket_id,
                    principalTable: "ticket",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "assignment_extension",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                assignment_id = table.Column<Guid>(type: "uuid", nullable: false),
                previous_end_date = table.Column<DateOnly>(type: "date", nullable: false),
                new_end_date = table.Column<DateOnly>(type: "date", nullable: false),
                created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_assignment_extension", x => x.id);
                table.ForeignKey(
                    name: "fk_assignment_extension_assignment_assignment_id",
                    column: x => x.assignment_id,
                    principalTable: "assignment",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_assignment_candidate_id",
            table: "assignment",
            column: "candidate_id");

        migrationBuilder.CreateIndex(
            name: "IX_Assignment_Id",
            table: "assignment",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_assignment_job_id",
            table: "assignment",
            column: "job_id");

        migrationBuilder.CreateIndex(
            name: "ix_assignment_ticket_id",
            table: "assignment",
            column: "ticket_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_assignment_extension_assignment_id",
            table: "assignment_extension",
            column: "assignment_id");

        migrationBuilder.CreateIndex(
            name: "IX_AssignmentExtension_Id",
            table: "assignment_extension",
            column: "id");
    }
}
