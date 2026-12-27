using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nullref.HireHub.DataStorage.TenantDataContext.Migrations.Migrations;

[DbContext(typeof(TenantMigrationContext))]
[Migration("20261009180000_AddCompanyWallboardShowsNames")]
public partial class AddCompanyWallboardShowsNames : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "wallboard_shows_names",
            table: "company",
            type: "boolean",
            nullable: false,
            defaultValue: false);
    }
}
