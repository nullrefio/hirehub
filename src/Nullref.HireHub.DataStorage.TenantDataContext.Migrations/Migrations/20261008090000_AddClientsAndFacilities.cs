using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nullref.HireHub.DataStorage.TenantDataContext.Migrations.Migrations;

[DbContext(typeof(TenantMigrationContext))]
[Migration("20261008090000_AddClientsAndFacilities")]
public partial class AddClientsAndFacilities : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "facility_id",
            table: "job",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "facility_id",
            table: "assignment",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "client",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "hirehub_ci"),
                kind = table.Column<int>(type: "integer", nullable: false),
                website = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "hirehub_ci"),
                phone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true, collation: "hirehub_ci"),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                external_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "hirehub_ci"),
                integration_client_id = table.Column<Guid>(type: "uuid", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_client", x => x.id);
                table.ForeignKey(
                    name: "fk_client_integration_client_integration_client_id",
                    column: x => x.integration_client_id,
                    principalTable: "integration_client",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "facility",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                client_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false, collation: "hirehub_ci"),
                address_line1 = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "hirehub_ci"),
                city = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "hirehub_ci"),
                state = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true, collation: "hirehub_ci"),
                postal_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true, collation: "hirehub_ci"),
                phone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                external_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_facility", x => x.id);
                table.ForeignKey(
                    name: "fk_facility_client_client_id",
                    column: x => x.client_id,
                    principalTable: "client",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "client_contact",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                client_id = table.Column<Guid>(type: "uuid", nullable: false),
                facility_id = table.Column<Guid>(type: "uuid", nullable: true),
                first_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "hirehub_ci"),
                last_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "hirehub_ci"),
                title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true, collation: "hirehub_ci"),
                email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true, collation: "hirehub_ci"),
                phone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                role = table.Column<int>(type: "integer", nullable: false),
                is_primary = table.Column<bool>(type: "boolean", nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_client_contact", x => x.id);
                table.ForeignKey(
                    name: "fk_client_contact_client_client_id",
                    column: x => x.client_id,
                    principalTable: "client",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_client_contact_facility_facility_id",
                    column: x => x.facility_id,
                    principalTable: "facility",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_job_facility_id",
            table: "job",
            column: "facility_id");

        migrationBuilder.CreateIndex(
            name: "ix_assignment_facility_id",
            table: "assignment",
            column: "facility_id");

        migrationBuilder.CreateIndex(
            name: "IX_Client_Id",
            table: "client",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_client_integration_client_id",
            table: "client",
            column: "integration_client_id");

        migrationBuilder.CreateIndex(
            name: "ix_client_name",
            table: "client",
            column: "name");

        migrationBuilder.CreateIndex(
            name: "ix_client_contact_client_id",
            table: "client_contact",
            column: "client_id");

        migrationBuilder.CreateIndex(
            name: "ix_client_contact_facility_id",
            table: "client_contact",
            column: "facility_id");

        migrationBuilder.CreateIndex(
            name: "IX_ClientContact_Id",
            table: "client_contact",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_facility_client_id_name",
            table: "facility",
            columns: new[] { "client_id", "name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Facility_Id",
            table: "facility",
            column: "id");

        migrationBuilder.AddForeignKey(
            name: "fk_assignment_facility_facility_id",
            table: "assignment",
            column: "facility_id",
            principalTable: "facility",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_job_facility_facility_id",
            table: "job",
            column: "facility_id",
            principalTable: "facility",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }
}
