using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nullref.HireHub.DataStorage.AdminDataContext.Migrations.Migrations;

[DbContext(typeof(AdminMigrationContext))]
[Migration("20260930100100_AddApiTokenIntegrationClient")]
public partial class AddApiTokenIntegrationClient : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "integration_client_id",
            schema: "admin",
            table: "api_token",
            type: "uuid",
            nullable: true);
    }
}
