using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nullref.HireHub.DataStorage.TenantDataContext.Migrations.Migrations;

[DbContext(typeof(TenantMigrationContext))]
[Migration("20261009100000_AddClientCredentialRequirements")]
public partial class AddClientCredentialRequirements : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "client_credential_requirement",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                client_id = table.Column<Guid>(type: "uuid", nullable: false),
                facility_id = table.Column<Guid>(type: "uuid", nullable: true),
                credential_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                is_required = table.Column<bool>(type: "boolean", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_client_credential_requirement", x => x.id);
                table.ForeignKey(
                    name: "fk_client_credential_requirement_client_client_id",
                    column: x => x.client_id,
                    principalTable: "client",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_client_credential_requirement_credential_type_credential_ty",
                    column: x => x.credential_type_id,
                    principalTable: "credential_type",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_client_credential_requirement_facility_facility_id",
                    column: x => x.facility_id,
                    principalTable: "facility",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_client_credential_requirement_client_id_facility_id_credent",
            table: "client_credential_requirement",
            columns: new[] { "client_id", "facility_id", "credential_type_id" },
            unique: true)
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.CreateIndex(
            name: "ix_client_credential_requirement_credential_type_id",
            table: "client_credential_requirement",
            column: "credential_type_id");

        migrationBuilder.CreateIndex(
            name: "ix_client_credential_requirement_facility_id",
            table: "client_credential_requirement",
            column: "facility_id");

        migrationBuilder.CreateIndex(
            name: "IX_ClientCredentialRequirement_Id",
            table: "client_credential_requirement",
            column: "id");
    }
}
