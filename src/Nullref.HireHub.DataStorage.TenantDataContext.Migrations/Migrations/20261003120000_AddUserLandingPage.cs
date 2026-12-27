using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nullref.HireHub.DataStorage.TenantDataContext.Migrations.Migrations;

[DbContext(typeof(TenantMigrationContext))]
[Migration("20261003120000_AddUserLandingPage")]
public partial class AddUserLandingPage : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "landing_page",
            table: "user_account",
            type: "integer",
            nullable: false,
            defaultValue: 0);
    }
}
