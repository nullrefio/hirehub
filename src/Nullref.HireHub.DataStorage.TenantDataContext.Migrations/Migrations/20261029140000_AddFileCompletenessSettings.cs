using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nullref.HireHub.DataStorage.TenantDataContext.Migrations.Migrations;

[DbContext(typeof(TenantMigrationContext))]
[Migration("20261029140000_AddFileCompletenessSettings")]
public partial class AddFileCompletenessSettings : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "role",
            table: "credential_type",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "show_hcss_measure_ids",
            table: "company",
            type: "boolean",
            nullable: false,
            defaultValue: false);
    }
}
