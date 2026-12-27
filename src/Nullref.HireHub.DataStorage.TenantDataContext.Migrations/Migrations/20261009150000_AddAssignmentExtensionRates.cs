using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nullref.HireHub.DataStorage.TenantDataContext.Migrations.Migrations;

[DbContext(typeof(TenantMigrationContext))]
[Migration("20261009150000_AddAssignmentExtensionRates")]
public partial class AddAssignmentExtensionRates : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "previous_pay_rate",
            table: "assignment_extension",
            type: "numeric",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "previous_bill_rate",
            table: "assignment_extension",
            type: "numeric",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "new_pay_rate",
            table: "assignment_extension",
            type: "numeric",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "new_bill_rate",
            table: "assignment_extension",
            type: "numeric",
            nullable: true);
    }
}
