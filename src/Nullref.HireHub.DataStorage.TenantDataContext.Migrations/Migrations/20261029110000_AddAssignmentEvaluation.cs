using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nullref.HireHub.DataStorage.TenantDataContext.Migrations.Migrations;

[DbContext(typeof(TenantMigrationContext))]
[Migration("20261029110000_AddAssignmentEvaluation")]
public partial class AddAssignmentEvaluation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "assignment_evaluation",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                assignment_id = table.Column<Guid>(type: "uuid", nullable: false),
                source = table.Column<int>(type: "integer", nullable: false),
                rating = table.Column<int>(type: "integer", nullable: true),
                would_rehire = table.Column<bool>(type: "boolean", nullable: true),
                do_not_return = table.Column<bool>(type: "boolean", nullable: false),
                do_not_return_scope = table.Column<int>(type: "integer", nullable: true),
                note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true, collation: "hirehub_ci"),
                recorded_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                recorded_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                client_contact_id = table.Column<Guid>(type: "uuid", nullable: true),
                do_not_return_set_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                do_not_return_set_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                do_not_return_cleared_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                do_not_return_cleared_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                do_not_return_cleared_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_assignment_evaluation", x => x.id);
                table.ForeignKey(
                    name: "fk_assignment_evaluation_assignment_assignment_id",
                    column: x => x.assignment_id,
                    principalTable: "assignment",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_assignment_evaluation_assignment_id_source",
            table: "assignment_evaluation",
            columns: new[] { "assignment_id", "source" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_AssignmentEvaluation_Id",
            table: "assignment_evaluation",
            column: "id");
    }
}
