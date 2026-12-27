using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nullref.HireHub.DataStorage.TenantDataContext.Migrations.Migrations;

[DbContext(typeof(TenantMigrationContext))]
[Migration("20261009140000_AddSavedViewQueuePin")]
public partial class AddSavedViewQueuePin : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "queue_pinned",
            table: "saved_view",
            type: "boolean",
            nullable: false,
            defaultValue: false);
    }
}
