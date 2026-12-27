using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nullref.HireHub.DataStorage.TenantDataContext.Migrations.Migrations;

[DbContext(typeof(TenantMigrationContext))]
[Migration("20261029100000_AddAssignmentCancellation")]
public partial class AddAssignmentCancellation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "cancellation_reason_id",
            table: "assignment",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "cancelled_at",
            table: "assignment",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "cancelled_by",
            table: "assignment",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "assignment_cancellation_reason",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "hirehub_ci"),
                default_cancelled_by = table.Column<int>(type: "integer", nullable: true),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_assignment_cancellation_reason", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_assignment_cancellation_reason_id",
            table: "assignment",
            column: "cancellation_reason_id");

        migrationBuilder.CreateIndex(
            name: "ix_assignment_cancellation_reason_name",
            table: "assignment_cancellation_reason",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_AssignmentCancellationReason_Id",
            table: "assignment_cancellation_reason",
            column: "id");

        migrationBuilder.AddForeignKey(
            name: "fk_assignment_assignment_cancellation_reason_cancellation_reas",
            table: "assignment",
            column: "cancellation_reason_id",
            principalTable: "assignment_cancellation_reason",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }
}
