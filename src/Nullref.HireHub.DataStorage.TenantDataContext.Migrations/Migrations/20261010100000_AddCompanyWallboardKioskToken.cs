using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nullref.HireHub.DataStorage.TenantDataContext.Migrations.Migrations;

[DbContext(typeof(TenantMigrationContext))]
[Migration("20261010100000_AddCompanyWallboardKioskToken")]
public partial class AddCompanyWallboardKioskToken : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "wallboard_kiosk_token_hash",
            table: "company",
            type: "character varying(64)",
            maxLength: 64,
            nullable: true,
            collation: "hirehub_ci");

        migrationBuilder.AddColumn<DateTime>(
            name: "wallboard_kiosk_token_created_at",
            table: "company",
            type: "timestamp with time zone",
            nullable: true);
    }
}
