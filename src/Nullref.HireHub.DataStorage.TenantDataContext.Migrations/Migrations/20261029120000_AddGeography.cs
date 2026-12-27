using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nullref.HireHub.DataStorage.TenantDataContext.Migrations.Migrations;

[DbContext(typeof(TenantMigrationContext))]
[Migration("20261029120000_AddGeography")]
public partial class AddGeography : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<double>(
            name: "latitude",
            table: "facility",
            type: "double precision",
            nullable: true);

        migrationBuilder.AddColumn<double>(
            name: "longitude",
            table: "facility",
            type: "double precision",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "local_radius_miles",
            table: "company",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "home_city",
            table: "candidate",
            type: "character varying(100)",
            maxLength: 100,
            nullable: true,
            collation: "hirehub_ci");

        migrationBuilder.AddColumn<double>(
            name: "home_latitude",
            table: "candidate",
            type: "double precision",
            nullable: true);

        migrationBuilder.AddColumn<double>(
            name: "home_longitude",
            table: "candidate",
            type: "double precision",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "home_postal_code",
            table: "candidate",
            type: "character varying(10)",
            maxLength: 10,
            nullable: true,
            collation: "hirehub_ci");

        migrationBuilder.AddColumn<string>(
            name: "home_state",
            table: "candidate",
            type: "character varying(2)",
            maxLength: 2,
            nullable: true,
            collation: "hirehub_ci");

        migrationBuilder.CreateIndex(
            name: "ix_candidate_home_latitude_home_longitude",
            table: "candidate",
            columns: new[] { "home_latitude", "home_longitude" });
    }
}
