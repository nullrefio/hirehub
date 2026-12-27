using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nullref.HireHub.DataStorage.TenantDataContext.Migrations.Migrations;

[DbContext(typeof(TenantMigrationContext))]
[Migration("20261009160000_AddRecruiterTargets")]
public partial class AddRecruiterTargets : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "recruiter_target",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: true),
                metric = table.Column<int>(type: "integer", nullable: false),
                per_week = table.Column<decimal>(type: "numeric", nullable: false),
                effective_from = table.Column<DateOnly>(type: "date", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_recruiter_target", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_RecruiterTarget_Id",
            table: "recruiter_target",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_recruiter_target_user_id_metric_effective_from",
            table: "recruiter_target",
            columns: new[] { "user_id", "metric", "effective_from" },
            unique: true)
            .Annotation("Npgsql:NullsDistinct", false);
    }
}
