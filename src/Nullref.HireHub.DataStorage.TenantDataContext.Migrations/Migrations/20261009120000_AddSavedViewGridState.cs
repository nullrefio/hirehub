using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nullref.HireHub.DataStorage.TenantDataContext.Migrations.Migrations;

[DbContext(typeof(TenantMigrationContext))]
[Migration("20261009120000_AddSavedViewGridState")]
public partial class AddSavedViewGridState : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<List<string>>(
            name: "grid_columns",
            table: "saved_view",
            type: "text[]",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "grid_sort",
            table: "saved_view",
            type: "character varying(60)",
            maxLength: 60,
            nullable: true,
            collation: "hirehub_ci");
    }
}
