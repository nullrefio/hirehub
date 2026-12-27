using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nullref.HireHub.DataStorage.TenantDataContext.Migrations.Migrations;

[DbContext(typeof(TenantMigrationContext))]
[Migration("20261009170000_AddScheduledDigest")]
public partial class AddScheduledDigest : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "scheduled_digest",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                day_of_week = table.Column<int>(type: "integer", nullable: false),
                hour = table.Column<int>(type: "integer", nullable: false),
                time_zone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, collation: "hirehub_ci"),
                channel = table.Column<int>(type: "integer", nullable: false),
                chat_channel_id = table.Column<Guid>(type: "uuid", nullable: true),
                sections = table.Column<int[]>(type: "integer[]", nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                last_slot_start_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                last_sent_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                last_error = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_scheduled_digest", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_scheduled_digest_user_id",
            table: "scheduled_digest",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "IX_ScheduledDigest_Id",
            table: "scheduled_digest",
            column: "id");
    }
}
