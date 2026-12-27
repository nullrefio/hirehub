using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nullref.HireHub.DataStorage.TenantDataContext.Migrations.Migrations;

[DbContext(typeof(TenantMigrationContext))]
[Migration("20261008100000_AddSubmittals")]
public partial class AddSubmittals : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "submittal",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                client_contact_id = table.Column<Guid>(type: "uuid", nullable: true),
                submitted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                submitted_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true, collation: "hirehub_ci"),
                bill_rate_presented = table.Column<decimal>(type: "numeric", nullable: true),
                pay_rate_presented = table.Column<decimal>(type: "numeric", nullable: true),
                status = table.Column<int>(type: "integer", nullable: false),
                client_responded_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                client_response_note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_submittal", x => x.id);
                table.ForeignKey(
                    name: "fk_submittal_client_contact_client_contact_id",
                    column: x => x.client_contact_id,
                    principalTable: "client_contact",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_submittal_ticket_ticket_id",
                    column: x => x.ticket_id,
                    principalTable: "ticket",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_submittal_client_contact_id",
            table: "submittal",
            column: "client_contact_id");

        migrationBuilder.CreateIndex(
            name: "IX_Submittal_Id",
            table: "submittal",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_submittal_ticket_id_submitted_at",
            table: "submittal",
            columns: new[] { "ticket_id", "submitted_at" });
    }
}
