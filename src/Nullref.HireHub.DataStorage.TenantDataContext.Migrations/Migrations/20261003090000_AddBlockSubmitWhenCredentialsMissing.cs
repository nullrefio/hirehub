using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nullref.HireHub.DataStorage.TenantDataContext.Migrations.Migrations;

[DbContext(typeof(TenantMigrationContext))]
[Migration("20261003090000_AddBlockSubmitWhenCredentialsMissing")]
public partial class AddBlockSubmitWhenCredentialsMissing : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "block_submit_when_credentials_missing",
            table: "company",
            type: "boolean",
            nullable: false,
            defaultValue: false);
    }
}
