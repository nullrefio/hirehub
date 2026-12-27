using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nullref.HireHub.DataStorage.TenantDataContext.Migrations.Migrations;

[DbContext(typeof(TenantMigrationContext))]
[Migration("20261009090000_AddCompanySubmittalFeedbackHours")]
public partial class AddCompanySubmittalFeedbackHours : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "submittal_feedback_hours",
            table: "company",
            type: "integer",
            nullable: false,
            defaultValue: 48);
    }
}
