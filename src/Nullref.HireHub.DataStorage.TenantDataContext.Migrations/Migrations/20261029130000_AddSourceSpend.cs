using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nullref.HireHub.DataStorage.TenantDataContext.Migrations.Migrations;

[DbContext(typeof(TenantMigrationContext))]
[Migration("20261029130000_AddSourceSpend")]
public partial class AddSourceSpend : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "source_spend",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                source = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "hirehub_ci"),
                source_key = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false, collation: "hirehub_ci"),
                integration_client_id = table.Column<Guid>(type: "uuid", nullable: true),
                month = table.Column<DateOnly>(type: "date", nullable: false),
                amount = table.Column<decimal>(type: "numeric", nullable: false),
                currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false, collation: "hirehub_ci"),
                note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_source_spend", x => x.id);
                table.ForeignKey(
                    name: "fk_source_spend_integration_client_integration_client_id",
                    column: x => x.integration_client_id,
                    principalTable: "integration_client",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_source_spend_integration_client_id",
            table: "source_spend",
            column: "integration_client_id");

        migrationBuilder.CreateIndex(
            name: "ix_source_spend_source_key_month",
            table: "source_spend",
            columns: new[] { "source_key", "month" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_SourceSpend_Id",
            table: "source_spend",
            column: "id");
    }
}
