using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nullref.HireHub.DataStorage.TenantDataContext.Migrations.Migrations;

[DbContext(typeof(TenantMigrationContext))]
[Migration("20261009130000_AddHotlists")]
public partial class AddHotlists : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "hotlist",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false, collation: "hirehub_ci"),
                description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true, collation: "hirehub_ci"),
                owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                share_scope = table.Column<int>(type: "integer", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_hotlist", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "hotlist_item",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                hotlist_id = table.Column<Guid>(type: "uuid", nullable: false),
                candidate_id = table.Column<Guid>(type: "uuid", nullable: true),
                job_id = table.Column<Guid>(type: "uuid", nullable: true),
                client_contact_id = table.Column<Guid>(type: "uuid", nullable: true),
                added_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                added_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                ordinal = table.Column<int>(type: "integer", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_hotlist_item", x => x.id);
                table.CheckConstraint("ck_hotlist_item_exactly_one_target", "num_nonnulls(candidate_id, job_id, client_contact_id) = 1");
                table.ForeignKey(
                    name: "fk_hotlist_item_candidate_candidate_id",
                    column: x => x.candidate_id,
                    principalTable: "candidate",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_hotlist_item_client_contact_client_contact_id",
                    column: x => x.client_contact_id,
                    principalTable: "client_contact",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_hotlist_item_hotlist_hotlist_id",
                    column: x => x.hotlist_id,
                    principalTable: "hotlist",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_hotlist_item_job_job_id",
                    column: x => x.job_id,
                    principalTable: "job",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Hotlist_Id",
            table: "hotlist",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_hotlist_owner_user_id_name",
            table: "hotlist",
            columns: new[] { "owner_user_id", "name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_hotlist_share_scope",
            table: "hotlist",
            column: "share_scope");

        migrationBuilder.CreateIndex(
            name: "ix_hotlist_item_candidate_id",
            table: "hotlist_item",
            column: "candidate_id");

        migrationBuilder.CreateIndex(
            name: "ix_hotlist_item_client_contact_id",
            table: "hotlist_item",
            column: "client_contact_id");

        migrationBuilder.CreateIndex(
            name: "ix_hotlist_item_hotlist_id_candidate_id",
            table: "hotlist_item",
            columns: new[] { "hotlist_id", "candidate_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_hotlist_item_hotlist_id_client_contact_id",
            table: "hotlist_item",
            columns: new[] { "hotlist_id", "client_contact_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_hotlist_item_hotlist_id_job_id",
            table: "hotlist_item",
            columns: new[] { "hotlist_id", "job_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_hotlist_item_hotlist_id_ordinal",
            table: "hotlist_item",
            columns: new[] { "hotlist_id", "ordinal" });

        migrationBuilder.CreateIndex(
            name: "ix_hotlist_item_job_id",
            table: "hotlist_item",
            column: "job_id");

        migrationBuilder.CreateIndex(
            name: "IX_HotlistItem_Id",
            table: "hotlist_item",
            column: "id");
    }
}
