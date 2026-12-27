using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Nullref.HireHub.DataStorage.TenantDataContext.Migrations.Migrations;

[DbContext(typeof(TenantMigrationContext))]
[Migration("20261002070025_InitialCreate")]
public partial class InitialCreate : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "__data_migration",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                run_id = table.Column<Guid>(type: "uuid", nullable: false),
                migration_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false, collation: "hirehub_ci"),
                applied_date = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                elapsed = table.Column<int>(type: "integer", nullable: false),
                is_complete = table.Column<bool>(type: "boolean", nullable: false),
                description = table.Column<string>(type: "text", nullable: true, collation: "hirehub_ci"),
                run_always = table.Column<bool>(type: "boolean", nullable: false),
                error = table.Column<string>(type: "text", nullable: true, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk___data_migration", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "audit_entry",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                sequence_number = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                actor_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                actor_api_token_id = table.Column<Guid>(type: "uuid", nullable: true),
                actor_integration_client_id = table.Column<Guid>(type: "uuid", nullable: true),
                subject_type = table.Column<int>(type: "integer", nullable: false),
                subject_id = table.Column<Guid>(type: "uuid", nullable: false),
                action = table.Column<int>(type: "integer", nullable: false),
                data_class = table.Column<int>(type: "integer", nullable: false),
                purpose_code = table.Column<int>(type: "integer", nullable: false),
                occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                request_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "hirehub_ci"),
                ip_address = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true, collation: "hirehub_ci"),
                result = table.Column<int>(type: "integer", nullable: false),
                previous_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true, collation: "hirehub_ci"),
                hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_audit_entry", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "candidate",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                first_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "hirehub_ci"),
                last_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "hirehub_ci"),
                email = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "hirehub_ci"),
                phone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true, collation: "hirehub_ci"),
                source = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "hirehub_ci"),
                resume_url = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true, collation: "hirehub_ci"),
                resume_file_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "hirehub_ci"),
                tags = table.Column<List<string>>(type: "text[]", nullable: false),
                referred_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                identity_verification_status = table.Column<int>(type: "integer", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_candidate", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "candidate_data_deletion_request",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                email_normalized = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false, collation: "hirehub_ci"),
                status = table.Column<int>(type: "integer", nullable: false),
                reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true, collation: "hirehub_ci"),
                requested_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                processed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                processed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                processing_note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_candidate_data_deletion_request", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "candidate_login_token",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                email_normalized = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false, collation: "hirehub_ci"),
                token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, collation: "hirehub_ci"),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                consumed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                request_ip = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true, collation: "hirehub_ci"),
                channel = table.Column<int>(type: "integer", nullable: false),
                code_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true, collation: "hirehub_ci"),
                failed_attempts = table.Column<int>(type: "integer", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_candidate_login_token", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "chat_channel",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "hirehub_ci"),
                provider = table.Column<int>(type: "integer", nullable: false),
                webhook_url_protected = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false, collation: "hirehub_ci"),
                webhook_url_hint = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false, collation: "hirehub_ci"),
                events = table.Column<int[]>(type: "integer[]", nullable: false),
                include_candidate_names = table.Column<bool>(type: "boolean", nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                last_delivered_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                last_error = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_chat_channel", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "company",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "hirehub_ci"),
                website = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "hirehub_ci"),
                address = table.Column<string>(type: "text", nullable: true, collation: "hirehub_ci"),
                require_openings_for_jobs = table.Column<bool>(type: "boolean", nullable: false),
                require_openings_for_hires = table.Column<bool>(type: "boolean", nullable: false),
                require_compensation_range_for_posting = table.Column<bool>(type: "boolean", nullable: false),
                guaranteed_outcome_notification_enabled = table.Column<bool>(type: "boolean", nullable: false),
                show_outcome_reason_to_candidates = table.Column<bool>(type: "boolean", nullable: false),
                automations_enabled = table.Column<bool>(type: "boolean", nullable: false),
                sla_alerting_enabled = table.Column<bool>(type: "boolean", nullable: false),
                retention_purge_enabled = table.Column<bool>(type: "boolean", nullable: false),
                identity_verification_enabled = table.Column<bool>(type: "boolean", nullable: false),
                feedback_reminders_enabled = table.Column<bool>(type: "boolean", nullable: false),
                feedback_reminder_after_hours = table.Column<int>(type: "integer", nullable: false),
                board_hide_closed_after_days = table.Column<int>(type: "integer", nullable: true),
                board_card_color_mode = table.Column<int>(type: "integer", nullable: false),
                board_card_pills = table.Column<string>(type: "jsonb", nullable: true),
                logo_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "hirehub_ci"),
                primary_color_hex = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true, collation: "hirehub_ci"),
                headline = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "hirehub_ci"),
                career_site_description = table.Column<string>(type: "text", nullable: true, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_company", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "conversation",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                ticket_id = table.Column<Guid>(type: "uuid", nullable: true),
                subject = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false, collation: "hirehub_ci"),
                last_message_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                last_message_preview = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_conversation", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "credential_type",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false, collation: "hirehub_ci"),
                description = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true, collation: "hirehub_ci"),
                category = table.Column<int>(type: "integer", nullable: false),
                requires_expiry = table.Column<bool>(type: "boolean", nullable: false),
                requires_number = table.Column<bool>(type: "boolean", nullable: false),
                requires_issuing_state = table.Column<bool>(type: "boolean", nullable: false),
                reminder_days = table.Column<List<int>>(type: "integer[]", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_credential_type", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "custom_field",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false, collation: "hirehub_ci"),
                type = table.Column<int>(type: "integer", nullable: false),
                is_required = table.Column<bool>(type: "boolean", nullable: false),
                display_order = table.Column<int>(type: "integer", nullable: false),
                is_confidential = table.Column<bool>(type: "boolean", nullable: false),
                ghost_text = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_custom_field", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "email_template",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "hirehub_ci"),
                subject = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false, collation: "hirehub_ci"),
                body = table.Column<string>(type: "text", nullable: false, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_email_template", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "legal_hold",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                scope = table.Column<int>(type: "integer", nullable: false),
                scope_id = table.Column<Guid>(type: "uuid", nullable: false),
                opened_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                opened_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                matter_ref = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "hirehub_ci"),
                closed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                closed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_legal_hold", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "offer_decline_reason",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_offer_decline_reason", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "offer_letter_template",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "hirehub_ci"),
                subject = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false, collation: "hirehub_ci"),
                body = table.Column<string>(type: "text", nullable: false, collation: "hirehub_ci"),
                version = table.Column<int>(type: "integer", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_offer_letter_template", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "party",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                staff_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                candidate_email = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_party", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "permission",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<int>(type: "integer", nullable: false),
                display_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false, collation: "hirehub_ci"),
                description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "hirehub_ci"),
                category = table.Column<int>(type: "integer", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_permission", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "pipeline",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false, collation: "hirehub_ci"),
                description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "hirehub_ci"),
                is_default = table.Column<bool>(type: "boolean", nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_pipeline", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "retention_policy",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                record_class = table.Column<int>(type: "integer", nullable: false),
                duration_days = table.Column<int>(type: "integer", nullable: false),
                basis = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false, collation: "hirehub_ci"),
                jurisdiction = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "hirehub_ci"),
                set_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                valid_from = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                valid_to = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_retention_policy", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "role",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false, collation: "hirehub_ci"),
                permissions = table.Column<int[]>(type: "integer[]", nullable: false),
                is_editable = table.Column<bool>(type: "boolean", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_role", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "saved_view",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "hirehub_ci"),
                owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                share_scope = table.Column<int>(type: "integer", nullable: false),
                subject = table.Column<int>(type: "integer", nullable: false),
                filter_ast = table.Column<string>(type: "jsonb", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_saved_view", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "spam_blocklist_entry",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                type = table.Column<int>(type: "integer", nullable: false),
                value = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false, collation: "hirehub_ci"),
                notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "hirehub_ci"),
                added_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_spam_blocklist_entry", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "staff_action_token",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, collation: "hirehub_ci"),
                purpose = table.Column<int>(type: "integer", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                subject_id = table.Column<Guid>(type: "uuid", nullable: false),
                stage_id = table.Column<Guid>(type: "uuid", nullable: true),
                target_stage_id = table.Column<Guid>(type: "uuid", nullable: true),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                consumed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                consumed_ip = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_staff_action_token", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "user_account",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                email = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false, collation: "hirehub_ci"),
                first_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "hirehub_ci"),
                last_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "hirehub_ci"),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                role_list = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                password_hash = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "hirehub_ci"),
                last_login_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_user_account", x => x.user_id);
            });

        migrationBuilder.CreateTable(
            name: "candidate_note",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                candidate_id = table.Column<Guid>(type: "uuid", nullable: false),
                author_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                body = table.Column<string>(type: "text", nullable: false, collation: "hirehub_ci"),
                kind = table.Column<int>(type: "integer", nullable: false),
                outcome = table.Column<int>(type: "integer", nullable: true),
                duration_seconds = table.Column<int>(type: "integer", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_candidate_note", x => x.id);
                table.ForeignKey(
                    name: "fk_candidate_note_candidate_candidate_id",
                    column: x => x.candidate_id,
                    principalTable: "candidate",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "candidate_source_history",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                candidate_id = table.Column<Guid>(type: "uuid", nullable: false),
                source = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "hirehub_ci"),
                valid_from = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                valid_to = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_candidate_source_history", x => x.id);
                table.ForeignKey(
                    name: "fk_candidate_source_history_candidate_candidate_id",
                    column: x => x.candidate_id,
                    principalTable: "candidate",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "outcome_reason",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "hirehub_ci"),
                stage_kind = table.Column<int>(type: "integer", nullable: false),
                default_email_template_id = table.Column<Guid>(type: "uuid", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_outcome_reason", x => x.id);
                table.ForeignKey(
                    name: "fk_outcome_reason_email_template_default_email_template_id",
                    column: x => x.default_email_template_id,
                    principalTable: "email_template",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "candidate_availability",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                party_id = table.Column<Guid>(type: "uuid", nullable: false),
                windows = table.Column<string>(type: "jsonb", nullable: false),
                preferred_states = table.Column<List<string>>(type: "text[]", nullable: false),
                shift = table.Column<int>(type: "integer", nullable: true),
                min_weeks = table.Column<int>(type: "integer", nullable: true),
                max_weeks = table.Column<int>(type: "integer", nullable: true),
                min_rate = table.Column<decimal>(type: "numeric", nullable: true),
                rate_period = table.Column<int>(type: "integer", nullable: true),
                specialties = table.Column<List<string>>(type: "text[]", nullable: false),
                travel_preference = table.Column<int>(type: "integer", nullable: true),
                notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true, collation: "hirehub_ci"),
                confirmed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                stale_reminder_sent_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_candidate_availability", x => x.id);
                table.ForeignKey(
                    name: "fk_candidate_availability_party_party_id",
                    column: x => x.party_id,
                    principalTable: "party",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "candidate_credential",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                party_id = table.Column<Guid>(type: "uuid", nullable: false),
                credential_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "hirehub_ci"),
                issuing_state = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true, collation: "hirehub_ci"),
                issued_on = table.Column<DateOnly>(type: "date", nullable: true),
                expires_on = table.Column<DateOnly>(type: "date", nullable: true),
                status = table.Column<int>(type: "integer", nullable: false),
                reviewed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                reviewed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                rejection_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "hirehub_ci"),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false, collation: "hirehub_ci"),
                content_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "hirehub_ci"),
                size_bytes = table.Column<long>(type: "bigint", nullable: false),
                uploaded_via = table.Column<int>(type: "integer", nullable: false),
                last_reminder_days = table.Column<int>(type: "integer", nullable: true),
                last_reminder_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_candidate_credential", x => x.id);
                table.ForeignKey(
                    name: "fk_candidate_credential_credential_type_credential_type_id",
                    column: x => x.credential_type_id,
                    principalTable: "credential_type",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_candidate_credential_party_party_id",
                    column: x => x.party_id,
                    principalTable: "party",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "candidate_qr_code",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                party_id = table.Column<Guid>(type: "uuid", nullable: false),
                code = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, collation: "hirehub_ci"),
                expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_candidate_qr_code", x => x.id);
                table.ForeignKey(
                    name: "fk_candidate_qr_code_party_party_id",
                    column: x => x.party_id,
                    principalTable: "party",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "conversation_participant",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                conversation_id = table.Column<Guid>(type: "uuid", nullable: false),
                party_id = table.Column<Guid>(type: "uuid", nullable: false),
                last_read_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                is_archived = table.Column<bool>(type: "boolean", nullable: false),
                last_notified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_conversation_participant", x => x.id);
                table.ForeignKey(
                    name: "fk_conversation_participant_conversation_conversation_id",
                    column: x => x.conversation_id,
                    principalTable: "conversation",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_conversation_participant_party_party_id",
                    column: x => x.party_id,
                    principalTable: "party",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "device_registration",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                party_id = table.Column<Guid>(type: "uuid", nullable: false),
                device_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, collation: "hirehub_ci"),
                platform = table.Column<int>(type: "integer", nullable: false),
                push_token = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true, collation: "hirehub_ci"),
                app_version = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false, collation: "hirehub_ci"),
                locale = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true, collation: "hirehub_ci"),
                time_zone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true, collation: "hirehub_ci"),
                last_seen_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_device_registration", x => x.id);
                table.ForeignKey(
                    name: "fk_device_registration_party_party_id",
                    column: x => x.party_id,
                    principalTable: "party",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "message",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                conversation_id = table.Column<Guid>(type: "uuid", nullable: false),
                sender_party_id = table.Column<Guid>(type: "uuid", nullable: false),
                body = table.Column<string>(type: "text", nullable: false, collation: "hirehub_ci"),
                sent_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_message", x => x.id);
                table.ForeignKey(
                    name: "fk_message_conversation_conversation_id",
                    column: x => x.conversation_id,
                    principalTable: "conversation",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_message_party_sender_party_id",
                    column: x => x.sender_party_id,
                    principalTable: "party",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "mobile_session",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                party_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<int>(type: "integer", nullable: false),
                refresh_token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, collation: "hirehub_ci"),
                device_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, collation: "hirehub_ci"),
                platform = table.Column<int>(type: "integer", nullable: false),
                app_version = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false, collation: "hirehub_ci"),
                device_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "hirehub_ci"),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                last_used_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                revoked_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                revoked_reason = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true, collation: "hirehub_ci"),
                replaced_by_session_id = table.Column<Guid>(type: "uuid", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_mobile_session", x => x.id);
                table.ForeignKey(
                    name: "fk_mobile_session_party_party_id",
                    column: x => x.party_id,
                    principalTable: "party",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "notification",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                party_id = table.Column<Guid>(type: "uuid", nullable: false),
                type = table.Column<int>(type: "integer", nullable: false),
                title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false, collation: "hirehub_ci"),
                body = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false, collation: "hirehub_ci"),
                data_json = table.Column<string>(type: "jsonb", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                read_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                push_status = table.Column<int>(type: "integer", nullable: false),
                push_attempts = table.Column<int>(type: "integer", nullable: false),
                pushed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_notification", x => x.id);
                table.ForeignKey(
                    name: "fk_notification_party_party_id",
                    column: x => x.party_id,
                    principalTable: "party",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "notification_preference",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                party_id = table.Column<Guid>(type: "uuid", nullable: false),
                type = table.Column<int>(type: "integer", nullable: false),
                push_enabled = table.Column<bool>(type: "boolean", nullable: false),
                email_enabled = table.Column<bool>(type: "boolean", nullable: false),
                quiet_hours_start = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                quiet_hours_end = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_notification_preference", x => x.id);
                table.ForeignKey(
                    name: "fk_notification_preference_party_party_id",
                    column: x => x.party_id,
                    principalTable: "party",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "integration_client",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false, collation: "hirehub_ci"),
                slug = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, collation: "hirehub_ci"),
                source_label = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "hirehub_ci"),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                default_pipeline_id = table.Column<Guid>(type: "uuid", nullable: true),
                default_recruiter_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "hirehub_ci"),
                can_read_postings = table.Column<bool>(type: "boolean", nullable: false),
                can_manage_users = table.Column<bool>(type: "boolean", nullable: false),
                send_user_invites = table.Column<bool>(type: "boolean", nullable: false),
                link_existing_users = table.Column<bool>(type: "boolean", nullable: false),
                default_user_role_id = table.Column<Guid>(type: "uuid", nullable: true),
                user_role_mapping = table.Column<string>(type: "jsonb", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_integration_client", x => x.id);
                table.ForeignKey(
                    name: "fk_integration_client_pipeline_default_pipeline_id",
                    column: x => x.default_pipeline_id,
                    principalTable: "pipeline",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "pipeline_stage",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                pipeline_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false, collation: "hirehub_ci"),
                candidate_facing_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true, collation: "hirehub_ci"),
                ordinal = table.Column<int>(type: "integer", nullable: false),
                kind = table.Column<int>(type: "integer", nullable: false),
                milestone = table.Column<int>(type: "integer", nullable: false),
                is_selection_procedure = table.Column<bool>(type: "boolean", nullable: false),
                target_days = table.Column<int>(type: "integer", nullable: true),
                min_tickets = table.Column<int>(type: "integer", nullable: true),
                max_tickets = table.Column<int>(type: "integer", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_pipeline_stage", x => x.id);
                table.ForeignKey(
                    name: "fk_pipeline_stage_pipeline_pipeline_id",
                    column: x => x.pipeline_id,
                    principalTable: "pipeline",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "board_card_color_rule",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                saved_view_id = table.Column<Guid>(type: "uuid", nullable: false),
                color_key = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, collation: "hirehub_ci"),
                ordinal = table.Column<int>(type: "integer", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_board_card_color_rule", x => x.id);
                table.ForeignKey(
                    name: "fk_board_card_color_rule_saved_view_saved_view_id",
                    column: x => x.saved_view_id,
                    principalTable: "saved_view",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "external_reference",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                integration_client_id = table.Column<Guid>(type: "uuid", nullable: false),
                entity_type = table.Column<int>(type: "integer", nullable: false),
                external_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "C"),
                local_id = table.Column<Guid>(type: "uuid", nullable: false),
                source_updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                client_profile = table.Column<string>(type: "jsonb", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_external_reference", x => x.id);
                table.ForeignKey(
                    name: "fk_external_reference_integration_client_integration_client_id",
                    column: x => x.integration_client_id,
                    principalTable: "integration_client",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "job",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false, collation: "hirehub_ci"),
                is_open = table.Column<bool>(type: "boolean", nullable: false),
                pipeline_id = table.Column<Guid>(type: "uuid", nullable: false),
                is_confidential = table.Column<bool>(type: "boolean", nullable: false),
                recruiter_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                description = table.Column<string>(type: "text", nullable: true, collation: "hirehub_ci"),
                location = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "hirehub_ci"),
                is_posted = table.Column<bool>(type: "boolean", nullable: false),
                posted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                compensation_min = table.Column<decimal>(type: "numeric", nullable: true),
                compensation_max = table.Column<decimal>(type: "numeric", nullable: true),
                compensation_currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true, collation: "hirehub_ci"),
                compensation_period = table.Column<int>(type: "integer", nullable: true),
                external_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "C"),
                specialty = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "hirehub_ci"),
                color = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true, collation: "hirehub_ci"),
                facility = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true, collation: "hirehub_ci"),
                summary = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true, collation: "hirehub_ci"),
                employment_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "hirehub_ci"),
                start_date = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                duration_weeks = table.Column<int>(type: "integer", nullable: true),
                shift = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "hirehub_ci"),
                integration_client_id = table.Column<Guid>(type: "uuid", nullable: true),
                source_updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                external_url = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_job", x => x.id);
                table.ForeignKey(
                    name: "fk_job_integration_client_integration_client_id",
                    column: x => x.integration_client_id,
                    principalTable: "integration_client",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_job_pipeline_pipeline_id",
                    column: x => x.pipeline_id,
                    principalTable: "pipeline",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "stage_transition",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                pipeline_id = table.Column<Guid>(type: "uuid", nullable: false),
                from_stage_id = table.Column<Guid>(type: "uuid", nullable: true),
                to_stage_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false, collation: "hirehub_ci"),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stage_transition", x => x.id);
                table.ForeignKey(
                    name: "fk_stage_transition_pipeline_pipeline_id",
                    column: x => x.pipeline_id,
                    principalTable: "pipeline",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stage_transition_pipeline_stage_from_stage_id",
                    column: x => x.from_stage_id,
                    principalTable: "pipeline_stage",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_stage_transition_pipeline_stage_to_stage_id",
                    column: x => x.to_stage_id,
                    principalTable: "pipeline_stage",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "application_funnel_event",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                job_id = table.Column<Guid>(type: "uuid", nullable: false),
                session_id = table.Column<Guid>(type: "uuid", nullable: false),
                custom_field_id = table.Column<Guid>(type: "uuid", nullable: true),
                event_type = table.Column<int>(type: "integer", nullable: false),
                occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_application_funnel_event", x => x.id);
                table.ForeignKey(
                    name: "fk_application_funnel_event_job_job_id",
                    column: x => x.job_id,
                    principalTable: "job",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "automation_rule",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false, collation: "hirehub_ci"),
                job_id = table.Column<Guid>(type: "uuid", nullable: true),
                trigger_kind = table.Column<int>(type: "integer", nullable: false),
                trigger_stage_id = table.Column<Guid>(type: "uuid", nullable: true),
                trigger_days = table.Column<int>(type: "integer", nullable: true),
                condition = table.Column<string>(type: "jsonb", nullable: true),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_automation_rule", x => x.id);
                table.ForeignKey(
                    name: "fk_automation_rule_job_job_id",
                    column: x => x.job_id,
                    principalTable: "job",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "job_credential_requirement",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                job_id = table.Column<Guid>(type: "uuid", nullable: false),
                credential_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                is_required = table.Column<bool>(type: "boolean", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_job_credential_requirement", x => x.id);
                table.ForeignKey(
                    name: "fk_job_credential_requirement_credential_type_credential_type_",
                    column: x => x.credential_type_id,
                    principalTable: "credential_type",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_job_credential_requirement_job_job_id",
                    column: x => x.job_id,
                    principalTable: "job",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "job_custom_field",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                job_id = table.Column<Guid>(type: "uuid", nullable: false),
                custom_field_id = table.Column<Guid>(type: "uuid", nullable: false),
                display_order = table.Column<int>(type: "integer", nullable: false),
                is_required_override = table.Column<bool>(type: "boolean", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_job_custom_field", x => x.id);
                table.ForeignKey(
                    name: "fk_job_custom_field_custom_field_custom_field_id",
                    column: x => x.custom_field_id,
                    principalTable: "custom_field",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_job_custom_field_job_job_id",
                    column: x => x.job_id,
                    principalTable: "job",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "job_event",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                job_id = table.Column<Guid>(type: "uuid", nullable: false),
                event_type = table.Column<int>(type: "integer", nullable: false),
                occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                actor_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_job_event", x => x.id);
                table.ForeignKey(
                    name: "fk_job_event_job_job_id",
                    column: x => x.job_id,
                    principalTable: "job",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "job_kickoff",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                job_id = table.Column<Guid>(type: "uuid", nullable: false),
                objectives = table.Column<string>(type: "text", nullable: false, collation: "hirehub_ci"),
                qualifications = table.Column<string>(type: "text", nullable: false, collation: "hirehub_ci"),
                hiring_manager_approved_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                hiring_manager_approved_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                recruiter_approved_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                recruiter_approved_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                coordinator_approved_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                coordinator_approved_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_job_kickoff", x => x.id);
                table.ForeignKey(
                    name: "fk_job_kickoff_job_job_id",
                    column: x => x.job_id,
                    principalTable: "job",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "job_posting_snapshot",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                job_id = table.Column<Guid>(type: "uuid", nullable: false),
                title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false, collation: "hirehub_ci"),
                description = table.Column<string>(type: "text", nullable: true, collation: "hirehub_ci"),
                location = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "hirehub_ci"),
                captured_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                compensation_min = table.Column<decimal>(type: "numeric", nullable: true),
                compensation_max = table.Column<decimal>(type: "numeric", nullable: true),
                compensation_currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true, collation: "hirehub_ci"),
                compensation_period = table.Column<int>(type: "integer", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_job_posting_snapshot", x => x.id);
                table.ForeignKey(
                    name: "fk_job_posting_snapshot_job_job_id",
                    column: x => x.job_id,
                    principalTable: "job",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "job_recruiter_history",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                job_id = table.Column<Guid>(type: "uuid", nullable: false),
                recruiter_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                valid_from = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                valid_to = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_job_recruiter_history", x => x.id);
                table.ForeignKey(
                    name: "fk_job_recruiter_history_job_job_id",
                    column: x => x.job_id,
                    principalTable: "job",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "job_role_actor",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                job_id = table.Column<Guid>(type: "uuid", nullable: false),
                job_role = table.Column<int>(type: "integer", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_job_role_actor", x => x.id);
                table.ForeignKey(
                    name: "fk_job_role_actor_job_job_id",
                    column: x => x.job_id,
                    principalTable: "job",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "opening",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                job_id = table.Column<Guid>(type: "uuid", nullable: false),
                opening_code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false, collation: "hirehub_ci"),
                approval_status = table.Column<int>(type: "integer", nullable: false),
                approved_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                approved_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                opened_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                closed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                close_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "hirehub_ci"),
                filled_by_ticket_id = table.Column<Guid>(type: "uuid", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_opening", x => x.id);
                table.ForeignKey(
                    name: "fk_opening_job_job_id",
                    column: x => x.job_id,
                    principalTable: "job",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "scorecard",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                job_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_scorecard", x => x.id);
                table.ForeignKey(
                    name: "fk_scorecard_job_job_id",
                    column: x => x.job_id,
                    principalTable: "job",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ticket",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false, collation: "hirehub_ci"),
                candidate_id = table.Column<Guid>(type: "uuid", nullable: false),
                job_id = table.Column<Guid>(type: "uuid", nullable: false),
                current_stage_id = table.Column<Guid>(type: "uuid", nullable: false),
                current_stage_entered_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                assigned_to_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                portal_token = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, collation: "hirehub_ci"),
                custom_field_values = table.Column<string>(type: "jsonb", nullable: false),
                integrity_flagged = table.Column<bool>(type: "boolean", nullable: false),
                integrity_flag_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "hirehub_ci"),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false),
                deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                deleted_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                integration_client_id = table.Column<Guid>(type: "uuid", nullable: true),
                source = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true, collation: "hirehub_ci"),
                external_submission = table.Column<string>(type: "jsonb", nullable: true),
                blocked_reason = table.Column<string>(type: "character varying(280)", maxLength: 280, nullable: true, collation: "hirehub_ci"),
                blocked_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                blocked_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_ticket", x => x.id);
                table.ForeignKey(
                    name: "fk_ticket_candidate_candidate_id",
                    column: x => x.candidate_id,
                    principalTable: "candidate",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_ticket_integration_client_integration_client_id",
                    column: x => x.integration_client_id,
                    principalTable: "integration_client",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_ticket_job_job_id",
                    column: x => x.job_id,
                    principalTable: "job",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_ticket_pipeline_stage_current_stage_id",
                    column: x => x.current_stage_id,
                    principalTable: "pipeline_stage",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "transition_effect",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                stage_transition_id = table.Column<Guid>(type: "uuid", nullable: false),
                effect_kind = table.Column<int>(type: "integer", nullable: false),
                config = table.Column<string>(type: "jsonb", nullable: false),
                ordinal = table.Column<int>(type: "integer", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_transition_effect", x => x.id);
                table.ForeignKey(
                    name: "fk_transition_effect_stage_transition_stage_transition_id",
                    column: x => x.stage_transition_id,
                    principalTable: "stage_transition",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "transition_rule",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                stage_transition_id = table.Column<Guid>(type: "uuid", nullable: false),
                rule_kind = table.Column<int>(type: "integer", nullable: false),
                phase = table.Column<int>(type: "integer", nullable: false),
                config = table.Column<string>(type: "jsonb", nullable: false),
                ordinal = table.Column<int>(type: "integer", nullable: false),
                error_message = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_transition_rule", x => x.id);
                table.ForeignKey(
                    name: "fk_transition_rule_stage_transition_stage_transition_id",
                    column: x => x.stage_transition_id,
                    principalTable: "stage_transition",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "automation_action",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                automation_rule_id = table.Column<Guid>(type: "uuid", nullable: false),
                action_kind = table.Column<int>(type: "integer", nullable: false),
                config = table.Column<string>(type: "jsonb", nullable: false),
                ordinal = table.Column<int>(type: "integer", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_automation_action", x => x.id);
                table.ForeignKey(
                    name: "fk_automation_action_automation_rule_automation_rule_id",
                    column: x => x.automation_rule_id,
                    principalTable: "automation_rule",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "scorecard_category",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                scorecard_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "hirehub_ci"),
                display_order = table.Column<int>(type: "integer", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_scorecard_category", x => x.id);
                table.ForeignKey(
                    name: "fk_scorecard_category_scorecard_scorecard_id",
                    column: x => x.scorecard_id,
                    principalTable: "scorecard",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "automation_run",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                automation_rule_id = table.Column<Guid>(type: "uuid", nullable: false),
                ticket_id = table.Column<Guid>(type: "uuid", nullable: true),
                candidate_id = table.Column<Guid>(type: "uuid", nullable: true),
                trigger_kind = table.Column<int>(type: "integer", nullable: false),
                triggered_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                condition_passed = table.Column<bool>(type: "boolean", nullable: false),
                action_results = table.Column<string>(type: "jsonb", nullable: false),
                error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_automation_run", x => x.id);
                table.ForeignKey(
                    name: "fk_automation_run_automation_rule_automation_rule_id",
                    column: x => x.automation_rule_id,
                    principalTable: "automation_rule",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_automation_run_candidate_candidate_id",
                    column: x => x.candidate_id,
                    principalTable: "candidate",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_automation_run_ticket_ticket_id",
                    column: x => x.ticket_id,
                    principalTable: "ticket",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "interview_slot_offer",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                token = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, collation: "hirehub_ci"),
                status = table.Column<int>(type: "integer", nullable: false),
                expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                participant_user_ids = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_interview_slot_offer", x => x.id);
                table.ForeignKey(
                    name: "fk_interview_slot_offer_ticket_ticket_id",
                    column: x => x.ticket_id,
                    principalTable: "ticket",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "offer",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                status = table.Column<int>(type: "integer", nullable: false),
                compensation_amount = table.Column<decimal>(type: "numeric", nullable: false),
                compensation_currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false, collation: "hirehub_ci"),
                start_date = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                offer_letter_template_id = table.Column<Guid>(type: "uuid", nullable: true),
                rendered_subject = table.Column<string>(type: "text", nullable: true, collation: "hirehub_ci"),
                rendered_body = table.Column<string>(type: "text", nullable: true, collation: "hirehub_ci"),
                token = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true, collation: "hirehub_ci"),
                submitted_for_approval_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                approved_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                approved_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                rejected_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                rejected_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                rejection_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "hirehub_ci"),
                extended_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                signed_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "hirehub_ci"),
                signed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                offer_decline_reason_id = table.Column<Guid>(type: "uuid", nullable: true),
                declined_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                rescinded_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                rescinded_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_offer", x => x.id);
                table.ForeignKey(
                    name: "fk_offer_offer_decline_reason_offer_decline_reason_id",
                    column: x => x.offer_decline_reason_id,
                    principalTable: "offer_decline_reason",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_offer_offer_letter_template_offer_letter_template_id",
                    column: x => x.offer_letter_template_id,
                    principalTable: "offer_letter_template",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_offer_ticket_ticket_id",
                    column: x => x.ticket_id,
                    principalTable: "ticket",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "referral",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                referrer_party_id = table.Column<Guid>(type: "uuid", nullable: false),
                job_id = table.Column<Guid>(type: "uuid", nullable: true),
                referred_email = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true, collation: "hirehub_ci"),
                code = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, collation: "hirehub_ci"),
                status = table.Column<int>(type: "integer", nullable: false),
                ticket_id = table.Column<Guid>(type: "uuid", nullable: true),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                status_changed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_referral", x => x.id);
                table.ForeignKey(
                    name: "fk_referral_job_job_id",
                    column: x => x.job_id,
                    principalTable: "job",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_referral_party_referrer_party_id",
                    column: x => x.referrer_party_id,
                    principalTable: "party",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_referral_ticket_ticket_id",
                    column: x => x.ticket_id,
                    principalTable: "ticket",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ticket_email",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                email_template_id = table.Column<Guid>(type: "uuid", nullable: true),
                to_email = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false, collation: "hirehub_ci"),
                subject = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false, collation: "hirehub_ci"),
                body = table.Column<string>(type: "text", nullable: false, collation: "hirehub_ci"),
                sent_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                sent_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_ticket_email", x => x.id);
                table.ForeignKey(
                    name: "fk_ticket_email_email_template_email_template_id",
                    column: x => x.email_template_id,
                    principalTable: "email_template",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_ticket_email_ticket_ticket_id",
                    column: x => x.ticket_id,
                    principalTable: "ticket",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ticket_stage_transition",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                from_stage_id = table.Column<Guid>(type: "uuid", nullable: true),
                to_stage_id = table.Column<Guid>(type: "uuid", nullable: false),
                occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                actor_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                was_skipped = table.Column<bool>(type: "boolean", nullable: false),
                is_automated = table.Column<bool>(type: "boolean", nullable: false),
                note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true, collation: "hirehub_ci"),
                outcome_reason_id = table.Column<Guid>(type: "uuid", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_ticket_stage_transition", x => x.id);
                table.ForeignKey(
                    name: "fk_ticket_stage_transition_outcome_reason_outcome_reason_id",
                    column: x => x.outcome_reason_id,
                    principalTable: "outcome_reason",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_ticket_stage_transition_pipeline_stage_from_stage_id",
                    column: x => x.from_stage_id,
                    principalTable: "pipeline_stage",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_ticket_stage_transition_pipeline_stage_to_stage_id",
                    column: x => x.to_stage_id,
                    principalTable: "pipeline_stage",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_ticket_stage_transition_ticket_ticket_id",
                    column: x => x.ticket_id,
                    principalTable: "ticket",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "scorecard_attribute",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                scorecard_category_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "hirehub_ci"),
                display_order = table.Column<int>(type: "integer", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_scorecard_attribute", x => x.id);
                table.ForeignKey(
                    name: "fk_scorecard_attribute_scorecard_category_scorecard_category_id",
                    column: x => x.scorecard_category_id,
                    principalTable: "scorecard_category",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "interview_panel",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                status = table.Column<int>(type: "integer", nullable: false),
                scheduled_start = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                scheduled_end = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                location = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true, collation: "hirehub_ci"),
                notes = table.Column<string>(type: "text", nullable: true, collation: "hirehub_ci"),
                interview_slot_offer_id = table.Column<Guid>(type: "uuid", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_interview_panel", x => x.id);
                table.ForeignKey(
                    name: "fk_interview_panel_interview_slot_offer_interview_slot_offer_id",
                    column: x => x.interview_slot_offer_id,
                    principalTable: "interview_slot_offer",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_interview_panel_ticket_ticket_id",
                    column: x => x.ticket_id,
                    principalTable: "ticket",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "interview_slot_option",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                interview_slot_offer_id = table.Column<Guid>(type: "uuid", nullable: false),
                start = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                end = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                was_selected = table.Column<bool>(type: "boolean", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_interview_slot_option", x => x.id);
                table.ForeignKey(
                    name: "fk_interview_slot_option_interview_slot_offer_interview_slot_o",
                    column: x => x.interview_slot_offer_id,
                    principalTable: "interview_slot_offer",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "feedback_reminder",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                interview_panel_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                reminder_number = table.Column<int>(type: "integer", nullable: false),
                sent_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_feedback_reminder", x => x.id);
                table.ForeignKey(
                    name: "fk_feedback_reminder_interview_panel_interview_panel_id",
                    column: x => x.interview_panel_id,
                    principalTable: "interview_panel",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "interview_kit",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                interview_panel_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_interview_kit", x => x.id);
                table.ForeignKey(
                    name: "fk_interview_kit_interview_panel_interview_panel_id",
                    column: x => x.interview_panel_id,
                    principalTable: "interview_panel",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "interview_panel_participant",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                interview_panel_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_interview_panel_participant", x => x.id);
                table.ForeignKey(
                    name: "fk_interview_panel_participant_interview_panel_interview_panel",
                    column: x => x.interview_panel_id,
                    principalTable: "interview_panel",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "custom_question",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                interview_kit_id = table.Column<Guid>(type: "uuid", nullable: false),
                text = table.Column<string>(type: "text", nullable: false, collation: "hirehub_ci"),
                scorecard_attribute_id = table.Column<Guid>(type: "uuid", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_custom_question", x => x.id);
                table.ForeignKey(
                    name: "fk_custom_question_interview_kit_interview_kit_id",
                    column: x => x.interview_kit_id,
                    principalTable: "interview_kit",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_custom_question_scorecard_attribute_scorecard_attribute_id",
                    column: x => x.scorecard_attribute_id,
                    principalTable: "scorecard_attribute",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "interview_kit_focus_attribute",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                interview_kit_id = table.Column<Guid>(type: "uuid", nullable: false),
                scorecard_attribute_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_interview_kit_focus_attribute", x => x.id);
                table.ForeignKey(
                    name: "fk_interview_kit_focus_attribute_interview_kit_interview_kit_id",
                    column: x => x.interview_kit_id,
                    principalTable: "interview_kit",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_interview_kit_focus_attribute_scorecard_attribute_scorecard",
                    column: x => x.scorecard_attribute_id,
                    principalTable: "scorecard_attribute",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "scorecard_submission",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                interview_kit_id = table.Column<Guid>(type: "uuid", nullable: false),
                interviewer_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                status = table.Column<int>(type: "integer", nullable: false),
                overall_recommendation = table.Column<int>(type: "integer", nullable: true),
                general_notes = table.Column<string>(type: "text", nullable: true, collation: "hirehub_ci"),
                submitted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_scorecard_submission", x => x.id);
                table.ForeignKey(
                    name: "fk_scorecard_submission_interview_kit_interview_kit_id",
                    column: x => x.interview_kit_id,
                    principalTable: "interview_kit",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "scorecard_submission_answer",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                scorecard_submission_id = table.Column<Guid>(type: "uuid", nullable: false),
                custom_question_id = table.Column<Guid>(type: "uuid", nullable: false),
                answer_text = table.Column<string>(type: "text", nullable: false, collation: "hirehub_ci"),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_scorecard_submission_answer", x => x.id);
                table.ForeignKey(
                    name: "fk_scorecard_submission_answer_custom_question_custom_question",
                    column: x => x.custom_question_id,
                    principalTable: "custom_question",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_scorecard_submission_answer_scorecard_submission_scorecard_",
                    column: x => x.scorecard_submission_id,
                    principalTable: "scorecard_submission",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "scorecard_submission_rating",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                scorecard_submission_id = table.Column<Guid>(type: "uuid", nullable: false),
                scorecard_attribute_id = table.Column<Guid>(type: "uuid", nullable: false),
                rating = table.Column<int>(type: "integer", nullable: false),
                created_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                created_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                modified_by = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true, collation: "hirehub_ci"),
                modified_timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_scorecard_submission_rating", x => x.id);
                table.ForeignKey(
                    name: "fk_scorecard_submission_rating_scorecard_attribute_scorecard_a",
                    column: x => x.scorecard_attribute_id,
                    principalTable: "scorecard_attribute",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_scorecard_submission_rating_scorecard_submission_scorecard_",
                    column: x => x.scorecard_submission_id,
                    principalTable: "scorecard_submission",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix___data_migration_migration_name",
            table: "__data_migration",
            column: "migration_name");

        migrationBuilder.CreateIndex(
            name: "IX_Migration_Id",
            table: "__data_migration",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_application_funnel_event_job_id_session_id",
            table: "application_funnel_event",
            columns: new[] { "job_id", "session_id" });

        migrationBuilder.CreateIndex(
            name: "IX_ApplicationFunnelEvent_Id",
            table: "application_funnel_event",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_audit_entry_ip_address",
            table: "audit_entry",
            column: "ip_address");

        migrationBuilder.CreateIndex(
            name: "ix_audit_entry_occurred_at",
            table: "audit_entry",
            column: "occurred_at");

        migrationBuilder.CreateIndex(
            name: "ix_audit_entry_sequence_number",
            table: "audit_entry",
            column: "sequence_number");

        migrationBuilder.CreateIndex(
            name: "ix_audit_entry_subject_type_subject_id",
            table: "audit_entry",
            columns: new[] { "subject_type", "subject_id" });

        migrationBuilder.CreateIndex(
            name: "IX_AuditEntry_Id",
            table: "audit_entry",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_automation_action_automation_rule_id",
            table: "automation_action",
            column: "automation_rule_id");

        migrationBuilder.CreateIndex(
            name: "IX_AutomationAction_Id",
            table: "automation_action",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_automation_rule_job_id",
            table: "automation_rule",
            column: "job_id");

        migrationBuilder.CreateIndex(
            name: "ix_automation_rule_trigger_kind_trigger_stage_id",
            table: "automation_rule",
            columns: new[] { "trigger_kind", "trigger_stage_id" });

        migrationBuilder.CreateIndex(
            name: "IX_AutomationRule_Id",
            table: "automation_rule",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_automation_run_automation_rule_id_ticket_id",
            table: "automation_run",
            columns: new[] { "automation_rule_id", "ticket_id" });

        migrationBuilder.CreateIndex(
            name: "ix_automation_run_candidate_id",
            table: "automation_run",
            column: "candidate_id");

        migrationBuilder.CreateIndex(
            name: "ix_automation_run_ticket_id",
            table: "automation_run",
            column: "ticket_id");

        migrationBuilder.CreateIndex(
            name: "ix_automation_run_triggered_at",
            table: "automation_run",
            column: "triggered_at");

        migrationBuilder.CreateIndex(
            name: "IX_AutomationRun_Id",
            table: "automation_run",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_board_card_color_rule_ordinal",
            table: "board_card_color_rule",
            column: "ordinal",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_board_card_color_rule_saved_view_id",
            table: "board_card_color_rule",
            column: "saved_view_id");

        migrationBuilder.CreateIndex(
            name: "IX_BoardCardColorRule_Id",
            table: "board_card_color_rule",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "IX_Candidate_Id",
            table: "candidate",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_candidate_availability_confirmed_at",
            table: "candidate_availability",
            column: "confirmed_at");

        migrationBuilder.CreateIndex(
            name: "ix_candidate_availability_party_id",
            table: "candidate_availability",
            column: "party_id");

        migrationBuilder.CreateIndex(
            name: "IX_CandidateAvailability_Id",
            table: "candidate_availability",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_candidate_credential_credential_type_id",
            table: "candidate_credential",
            column: "credential_type_id");

        migrationBuilder.CreateIndex(
            name: "ix_candidate_credential_expires_on",
            table: "candidate_credential",
            column: "expires_on");

        migrationBuilder.CreateIndex(
            name: "ix_candidate_credential_party_id_credential_type_id",
            table: "candidate_credential",
            columns: new[] { "party_id", "credential_type_id" });

        migrationBuilder.CreateIndex(
            name: "ix_candidate_credential_status",
            table: "candidate_credential",
            column: "status");

        migrationBuilder.CreateIndex(
            name: "IX_CandidateCredential_Id",
            table: "candidate_credential",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_candidate_data_deletion_request_email_normalized",
            table: "candidate_data_deletion_request",
            column: "email_normalized");

        migrationBuilder.CreateIndex(
            name: "ix_candidate_data_deletion_request_status",
            table: "candidate_data_deletion_request",
            column: "status");

        migrationBuilder.CreateIndex(
            name: "IX_CandidateDataDeletionRequest_Id",
            table: "candidate_data_deletion_request",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_candidate_login_token_email_normalized",
            table: "candidate_login_token",
            column: "email_normalized");

        migrationBuilder.CreateIndex(
            name: "ix_candidate_login_token_token_hash",
            table: "candidate_login_token",
            column: "token_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_CandidateLoginToken_Id",
            table: "candidate_login_token",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_candidate_note_candidate_id_created_timestamp",
            table: "candidate_note",
            columns: new[] { "candidate_id", "created_timestamp" });

        migrationBuilder.CreateIndex(
            name: "IX_CandidateNote_Id",
            table: "candidate_note",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_candidate_qr_code_code",
            table: "candidate_qr_code",
            column: "code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_candidate_qr_code_party_id_expires_at",
            table: "candidate_qr_code",
            columns: new[] { "party_id", "expires_at" });

        migrationBuilder.CreateIndex(
            name: "IX_CandidateQrCode_Id",
            table: "candidate_qr_code",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_candidate_source_history_candidate_id",
            table: "candidate_source_history",
            column: "candidate_id",
            unique: true,
            filter: "valid_to IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_candidate_source_history_candidate_id_valid_from",
            table: "candidate_source_history",
            columns: new[] { "candidate_id", "valid_from" });

        migrationBuilder.CreateIndex(
            name: "IX_CandidateSourceHistory_Id",
            table: "candidate_source_history",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_chat_channel_is_active",
            table: "chat_channel",
            column: "is_active");

        migrationBuilder.CreateIndex(
            name: "IX_ChatChannel_Id",
            table: "chat_channel",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "IX_Company_Id",
            table: "company",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "IX_Conversation_Id",
            table: "conversation",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_conversation_last_message_timestamp",
            table: "conversation",
            column: "last_message_timestamp");

        migrationBuilder.CreateIndex(
            name: "ix_conversation_ticket_id",
            table: "conversation",
            column: "ticket_id");

        migrationBuilder.CreateIndex(
            name: "ix_conversation_participant_conversation_id_party_id",
            table: "conversation_participant",
            columns: new[] { "conversation_id", "party_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_conversation_participant_party_id",
            table: "conversation_participant",
            column: "party_id");

        migrationBuilder.CreateIndex(
            name: "IX_ConversationParticipant_Id",
            table: "conversation_participant",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_credential_type_name",
            table: "credential_type",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_CredentialType_Id",
            table: "credential_type",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "IX_CustomField_Id",
            table: "custom_field",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_custom_question_interview_kit_id",
            table: "custom_question",
            column: "interview_kit_id");

        migrationBuilder.CreateIndex(
            name: "ix_custom_question_scorecard_attribute_id",
            table: "custom_question",
            column: "scorecard_attribute_id");

        migrationBuilder.CreateIndex(
            name: "IX_CustomQuestion_Id",
            table: "custom_question",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_device_registration_party_id_device_id",
            table: "device_registration",
            columns: new[] { "party_id", "device_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_DeviceRegistration_Id",
            table: "device_registration",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_email_template_name",
            table: "email_template",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_EmailTemplate_Id",
            table: "email_template",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_external_reference_client_type_external_id",
            table: "external_reference",
            columns: new[] { "integration_client_id", "entity_type", "external_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_external_reference_entity_type_local_id",
            table: "external_reference",
            columns: new[] { "entity_type", "local_id" });

        migrationBuilder.CreateIndex(
            name: "IX_ExternalReference_Id",
            table: "external_reference",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_feedback_reminder_interview_panel_id_user_id_reminder_number",
            table: "feedback_reminder",
            columns: new[] { "interview_panel_id", "user_id", "reminder_number" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_FeedbackReminder_Id",
            table: "feedback_reminder",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_integration_client_default_pipeline_id",
            table: "integration_client",
            column: "default_pipeline_id");

        migrationBuilder.CreateIndex(
            name: "ix_integration_client_slug",
            table: "integration_client",
            column: "slug",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_IntegrationClient_Id",
            table: "integration_client",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_interview_kit_interview_panel_id",
            table: "interview_kit",
            column: "interview_panel_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_InterviewKit_Id",
            table: "interview_kit",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_interview_kit_focus_attribute_interview_kit_id_scorecard_at",
            table: "interview_kit_focus_attribute",
            columns: new[] { "interview_kit_id", "scorecard_attribute_id" });

        migrationBuilder.CreateIndex(
            name: "ix_interview_kit_focus_attribute_scorecard_attribute_id",
            table: "interview_kit_focus_attribute",
            column: "scorecard_attribute_id");

        migrationBuilder.CreateIndex(
            name: "IX_InterviewKitFocusAttribute_Id",
            table: "interview_kit_focus_attribute",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_interview_panel_interview_slot_offer_id",
            table: "interview_panel",
            column: "interview_slot_offer_id");

        migrationBuilder.CreateIndex(
            name: "ix_interview_panel_ticket_id",
            table: "interview_panel",
            column: "ticket_id");

        migrationBuilder.CreateIndex(
            name: "IX_InterviewPanel_Id",
            table: "interview_panel",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_interview_panel_participant_interview_panel_id_user_id",
            table: "interview_panel_participant",
            columns: new[] { "interview_panel_id", "user_id" });

        migrationBuilder.CreateIndex(
            name: "IX_InterviewPanelParticipant_Id",
            table: "interview_panel_participant",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_interview_slot_offer_ticket_id",
            table: "interview_slot_offer",
            column: "ticket_id");

        migrationBuilder.CreateIndex(
            name: "ix_interview_slot_offer_token",
            table: "interview_slot_offer",
            column: "token");

        migrationBuilder.CreateIndex(
            name: "IX_InterviewSlotOffer_Id",
            table: "interview_slot_offer",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_interview_slot_option_interview_slot_offer_id",
            table: "interview_slot_option",
            column: "interview_slot_offer_id");

        migrationBuilder.CreateIndex(
            name: "IX_InterviewSlotOption_Id",
            table: "interview_slot_option",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "IX_Job_Id",
            table: "job",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_job_integration_client_id_external_id",
            table: "job",
            columns: new[] { "integration_client_id", "external_id" },
            unique: true,
            filter: "external_id IS NOT NULL")
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.CreateIndex(
            name: "ix_job_is_open",
            table: "job",
            column: "is_open");

        migrationBuilder.CreateIndex(
            name: "ix_job_is_posted",
            table: "job",
            column: "is_posted");

        migrationBuilder.CreateIndex(
            name: "ix_job_modified_timestamp",
            table: "job",
            column: "modified_timestamp");

        migrationBuilder.CreateIndex(
            name: "ix_job_pipeline_id",
            table: "job",
            column: "pipeline_id");

        migrationBuilder.CreateIndex(
            name: "ix_job_credential_requirement_credential_type_id",
            table: "job_credential_requirement",
            column: "credential_type_id");

        migrationBuilder.CreateIndex(
            name: "ix_job_credential_requirement_job_id_credential_type_id",
            table: "job_credential_requirement",
            columns: new[] { "job_id", "credential_type_id" });

        migrationBuilder.CreateIndex(
            name: "IX_JobCredentialRequirement_Id",
            table: "job_credential_requirement",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_job_custom_field_custom_field_id",
            table: "job_custom_field",
            column: "custom_field_id");

        migrationBuilder.CreateIndex(
            name: "ix_job_custom_field_job_id_custom_field_id",
            table: "job_custom_field",
            columns: new[] { "job_id", "custom_field_id" });

        migrationBuilder.CreateIndex(
            name: "ix_job_custom_field_job_id_display_order",
            table: "job_custom_field",
            columns: new[] { "job_id", "display_order" });

        migrationBuilder.CreateIndex(
            name: "IX_JobCustomField_Id",
            table: "job_custom_field",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_job_event_job_id_occurred_at",
            table: "job_event",
            columns: new[] { "job_id", "occurred_at" });

        migrationBuilder.CreateIndex(
            name: "IX_JobEvent_Id",
            table: "job_event",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_job_kickoff_job_id",
            table: "job_kickoff",
            column: "job_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_JobKickoff_Id",
            table: "job_kickoff",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_job_posting_snapshot_job_id_captured_at",
            table: "job_posting_snapshot",
            columns: new[] { "job_id", "captured_at" });

        migrationBuilder.CreateIndex(
            name: "IX_JobPostingSnapshot_Id",
            table: "job_posting_snapshot",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_job_recruiter_history_job_id",
            table: "job_recruiter_history",
            column: "job_id",
            unique: true,
            filter: "valid_to IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_job_recruiter_history_job_id_valid_from",
            table: "job_recruiter_history",
            columns: new[] { "job_id", "valid_from" });

        migrationBuilder.CreateIndex(
            name: "IX_JobRecruiterHistory_Id",
            table: "job_recruiter_history",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_job_role_actor_job_id",
            table: "job_role_actor",
            column: "job_id");

        migrationBuilder.CreateIndex(
            name: "ix_job_role_actor_job_id_job_role_user_id",
            table: "job_role_actor",
            columns: new[] { "job_id", "job_role", "user_id" });

        migrationBuilder.CreateIndex(
            name: "ix_job_role_actor_user_id",
            table: "job_role_actor",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "IX_JobRoleActor_Id",
            table: "job_role_actor",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_legal_hold_scope_scope_id",
            table: "legal_hold",
            columns: new[] { "scope", "scope_id" });

        migrationBuilder.CreateIndex(
            name: "IX_LegalHold_Id",
            table: "legal_hold",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_message_conversation_id_sent_timestamp",
            table: "message",
            columns: new[] { "conversation_id", "sent_timestamp" });

        migrationBuilder.CreateIndex(
            name: "IX_Message_Id",
            table: "message",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_message_sender_party_id",
            table: "message",
            column: "sender_party_id");

        migrationBuilder.CreateIndex(
            name: "ix_mobile_session_party_id",
            table: "mobile_session",
            column: "party_id");

        migrationBuilder.CreateIndex(
            name: "ix_mobile_session_refresh_token_hash",
            table: "mobile_session",
            column: "refresh_token_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_MobileSession_Id",
            table: "mobile_session",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "IX_Notification_Id",
            table: "notification",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_notification_party_id_created_at",
            table: "notification",
            columns: new[] { "party_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_notification_push_status_created_at",
            table: "notification",
            columns: new[] { "push_status", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_notification_preference_party_id_type",
            table: "notification_preference",
            columns: new[] { "party_id", "type" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_NotificationPreference_Id",
            table: "notification_preference",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "IX_Offer_Id",
            table: "offer",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_offer_offer_decline_reason_id",
            table: "offer",
            column: "offer_decline_reason_id");

        migrationBuilder.CreateIndex(
            name: "ix_offer_offer_letter_template_id",
            table: "offer",
            column: "offer_letter_template_id");

        migrationBuilder.CreateIndex(
            name: "ix_offer_ticket_id",
            table: "offer",
            column: "ticket_id");

        migrationBuilder.CreateIndex(
            name: "ix_offer_token",
            table: "offer",
            column: "token",
            unique: true,
            filter: "token IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_offer_decline_reason_name",
            table: "offer_decline_reason",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_OfferDeclineReason_Id",
            table: "offer_decline_reason",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_offer_letter_template_name",
            table: "offer_letter_template",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_OfferLetterTemplate_Id",
            table: "offer_letter_template",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "IX_Opening_Id",
            table: "opening",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_opening_job_id_approval_status",
            table: "opening",
            columns: new[] { "job_id", "approval_status" });

        migrationBuilder.CreateIndex(
            name: "ix_opening_opening_code",
            table: "opening",
            column: "opening_code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_outcome_reason_default_email_template_id",
            table: "outcome_reason",
            column: "default_email_template_id");

        migrationBuilder.CreateIndex(
            name: "ix_outcome_reason_stage_kind",
            table: "outcome_reason",
            column: "stage_kind");

        migrationBuilder.CreateIndex(
            name: "IX_OutcomeReason_Id",
            table: "outcome_reason",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_party_candidate_email",
            table: "party",
            column: "candidate_email",
            unique: true,
            filter: "candidate_email IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_Party_Id",
            table: "party",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_party_staff_user_id",
            table: "party",
            column: "staff_user_id",
            unique: true,
            filter: "staff_user_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_Permission_Id",
            table: "permission",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_permission_name",
            table: "permission",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Pipeline_Id",
            table: "pipeline",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_pipeline_is_default",
            table: "pipeline",
            column: "is_default",
            unique: true,
            filter: "is_default = true");

        migrationBuilder.CreateIndex(
            name: "ix_pipeline_stage_kind",
            table: "pipeline_stage",
            column: "kind");

        migrationBuilder.CreateIndex(
            name: "ix_pipeline_stage_pipeline_id_ordinal",
            table: "pipeline_stage",
            columns: new[] { "pipeline_id", "ordinal" });

        migrationBuilder.CreateIndex(
            name: "IX_PipelineStage_Id",
            table: "pipeline_stage",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_referral_code",
            table: "referral",
            column: "code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Referral_Id",
            table: "referral",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_referral_job_id",
            table: "referral",
            column: "job_id");

        migrationBuilder.CreateIndex(
            name: "ix_referral_referrer_party_id_created_at",
            table: "referral",
            columns: new[] { "referrer_party_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_referral_status",
            table: "referral",
            column: "status");

        migrationBuilder.CreateIndex(
            name: "ix_referral_ticket_id",
            table: "referral",
            column: "ticket_id");

        migrationBuilder.CreateIndex(
            name: "ix_retention_policy_record_class",
            table: "retention_policy",
            column: "record_class",
            unique: true,
            filter: "valid_to IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_RetentionPolicy_Id",
            table: "retention_policy",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "IX_Role_Id",
            table: "role",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_saved_view_owner_user_id",
            table: "saved_view",
            column: "owner_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_saved_view_subject_share_scope",
            table: "saved_view",
            columns: new[] { "subject", "share_scope" });

        migrationBuilder.CreateIndex(
            name: "IX_SavedView_Id",
            table: "saved_view",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "IX_Scorecard_Id",
            table: "scorecard",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_scorecard_job_id",
            table: "scorecard",
            column: "job_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_scorecard_attribute_scorecard_category_id_display_order",
            table: "scorecard_attribute",
            columns: new[] { "scorecard_category_id", "display_order" });

        migrationBuilder.CreateIndex(
            name: "IX_ScorecardAttribute_Id",
            table: "scorecard_attribute",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_scorecard_category_scorecard_id_display_order",
            table: "scorecard_category",
            columns: new[] { "scorecard_id", "display_order" });

        migrationBuilder.CreateIndex(
            name: "IX_ScorecardCategory_Id",
            table: "scorecard_category",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_scorecard_submission_interview_kit_id_interviewer_user_id",
            table: "scorecard_submission",
            columns: new[] { "interview_kit_id", "interviewer_user_id" });

        migrationBuilder.CreateIndex(
            name: "IX_ScorecardSubmission_Id",
            table: "scorecard_submission",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_scorecard_submission_answer_custom_question_id",
            table: "scorecard_submission_answer",
            column: "custom_question_id");

        migrationBuilder.CreateIndex(
            name: "ix_scorecard_submission_answer_scorecard_submission_id_custom_",
            table: "scorecard_submission_answer",
            columns: new[] { "scorecard_submission_id", "custom_question_id" });

        migrationBuilder.CreateIndex(
            name: "IX_ScorecardSubmissionAnswer_Id",
            table: "scorecard_submission_answer",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_scorecard_submission_rating_scorecard_attribute_id",
            table: "scorecard_submission_rating",
            column: "scorecard_attribute_id");

        migrationBuilder.CreateIndex(
            name: "ix_scorecard_submission_rating_scorecard_submission_id_scoreca",
            table: "scorecard_submission_rating",
            columns: new[] { "scorecard_submission_id", "scorecard_attribute_id" });

        migrationBuilder.CreateIndex(
            name: "IX_ScorecardSubmissionRating_Id",
            table: "scorecard_submission_rating",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_spam_blocklist_entry_type_value",
            table: "spam_blocklist_entry",
            columns: new[] { "type", "value" });

        migrationBuilder.CreateIndex(
            name: "IX_SpamBlocklistEntry_Id",
            table: "spam_blocklist_entry",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_staff_action_token_subject_id",
            table: "staff_action_token",
            column: "subject_id");

        migrationBuilder.CreateIndex(
            name: "ix_staff_action_token_token_hash",
            table: "staff_action_token",
            column: "token_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_StaffActionToken_Id",
            table: "staff_action_token",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_stage_transition_from_stage_id",
            table: "stage_transition",
            column: "from_stage_id");

        migrationBuilder.CreateIndex(
            name: "ix_stage_transition_pipeline_id_from_stage_id_to_stage_id",
            table: "stage_transition",
            columns: new[] { "pipeline_id", "from_stage_id", "to_stage_id" },
            unique: true,
            filter: "from_stage_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_stage_transition_pipeline_id_to_stage_id",
            table: "stage_transition",
            columns: new[] { "pipeline_id", "to_stage_id" },
            unique: true,
            filter: "from_stage_id IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_stage_transition_to_stage_id",
            table: "stage_transition",
            column: "to_stage_id");

        migrationBuilder.CreateIndex(
            name: "IX_StageTransition_Id",
            table: "stage_transition",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_ticket_candidate_id",
            table: "ticket",
            column: "candidate_id");

        migrationBuilder.CreateIndex(
            name: "ix_ticket_current_stage_id",
            table: "ticket",
            column: "current_stage_id");

        migrationBuilder.CreateIndex(
            name: "ix_ticket_current_stage_id_current_stage_entered_at",
            table: "ticket",
            columns: new[] { "current_stage_id", "current_stage_entered_at" });

        migrationBuilder.CreateIndex(
            name: "IX_Ticket_Id",
            table: "ticket",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_ticket_integration_client_id",
            table: "ticket",
            column: "integration_client_id");

        migrationBuilder.CreateIndex(
            name: "ix_ticket_is_deleted",
            table: "ticket",
            column: "is_deleted");

        migrationBuilder.CreateIndex(
            name: "ix_ticket_job_id",
            table: "ticket",
            column: "job_id");

        migrationBuilder.CreateIndex(
            name: "ix_ticket_modified_timestamp",
            table: "ticket",
            column: "modified_timestamp");

        migrationBuilder.CreateIndex(
            name: "ix_ticket_portal_token",
            table: "ticket",
            column: "portal_token");

        migrationBuilder.CreateIndex(
            name: "ix_ticket_email_email_template_id",
            table: "ticket_email",
            column: "email_template_id");

        migrationBuilder.CreateIndex(
            name: "ix_ticket_email_ticket_id_sent_at",
            table: "ticket_email",
            columns: new[] { "ticket_id", "sent_at" });

        migrationBuilder.CreateIndex(
            name: "IX_TicketEmail_Id",
            table: "ticket_email",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_ticket_stage_transition_from_stage_id",
            table: "ticket_stage_transition",
            column: "from_stage_id");

        migrationBuilder.CreateIndex(
            name: "ix_ticket_stage_transition_outcome_reason_id",
            table: "ticket_stage_transition",
            column: "outcome_reason_id");

        migrationBuilder.CreateIndex(
            name: "ix_ticket_stage_transition_ticket_id_occurred_at",
            table: "ticket_stage_transition",
            columns: new[] { "ticket_id", "occurred_at" });

        migrationBuilder.CreateIndex(
            name: "ix_ticket_stage_transition_to_stage_id_occurred_at",
            table: "ticket_stage_transition",
            columns: new[] { "to_stage_id", "occurred_at" });

        migrationBuilder.CreateIndex(
            name: "IX_TicketStageTransition_Id",
            table: "ticket_stage_transition",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_transition_effect_stage_transition_id",
            table: "transition_effect",
            column: "stage_transition_id");

        migrationBuilder.CreateIndex(
            name: "IX_TransitionEffect_Id",
            table: "transition_effect",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_transition_rule_stage_transition_id",
            table: "transition_rule",
            column: "stage_transition_id");

        migrationBuilder.CreateIndex(
            name: "IX_TransitionRule_Id",
            table: "transition_rule",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ix_user_account_email",
            table: "user_account",
            column: "email",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_UserAccount_UserId",
            table: "user_account",
            column: "user_id");
    }
}
