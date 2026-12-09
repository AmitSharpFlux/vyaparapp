using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1861 // Avoid constant arrays as arguments
#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Vyapar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBackgroundProcessing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_report_exports_status",
                table: "report_exports");

            migrationBuilder.DropIndex(
                name: "i_x_outbox_messages_tenant_id",
                table: "outbox_messages");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "dead_lettered_at",
                table: "outbox_messages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "duration_ms",
                table: "outbox_messages",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "idempotency_key",
                table: "outbox_messages",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_attempt_at",
                table: "outbox_messages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "locked_by",
                table: "outbox_messages",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "locked_until",
                table: "outbox_messages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "status",
                table: "outbox_messages",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "pending");

            migrationBuilder.CreateTable(
                name: "email_messages",
                columns: table => new
                {
                    email_message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: true),
                    category = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    recipient_email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    recipient_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    subject = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    body = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: false),
                    source_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_email_messages", x => x.email_message_id);
                    table.CheckConstraint("ck_email_messages_category", "category IN ('order_status', 'bulk_fulfillment', 'return_decision', 'payment_reminder', 'overdue_invoices', 'low_stock', 'daily_sales_summary', 'report_ready')");
                    table.CheckConstraint("ck_email_messages_status", "status IN ('pending', 'sent', 'failed')");
                    table.ForeignKey(
                        name: "f_k_email_messages_shops_shop_id",
                        column: x => x.shop_id,
                        principalTable: "shops",
                        principalColumn: "shop_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_email_messages_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "tenant_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "notification_preferences",
                columns: table => new
                {
                    notification_preference_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    category = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    in_app_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    email_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    updated_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_notification_preferences", x => x.notification_preference_id);
                    table.CheckConstraint("ck_notification_preferences_category", "category IN ('order_status', 'bulk_fulfillment', 'return_decision', 'payment_reminder', 'overdue_invoices', 'low_stock', 'daily_sales_summary', 'report_ready')");
                    table.ForeignKey(
                        name: "f_k_notification_preferences_shops_shop_id",
                        column: x => x.shop_id,
                        principalTable: "shops",
                        principalColumn: "shop_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_notification_preferences_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "tenant_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "notifications",
                columns: table => new
                {
                    notification_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recipient_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    category = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    body = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    link = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    source_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_notifications", x => x.notification_id);
                    table.CheckConstraint("ck_notifications_category", "category IN ('order_status', 'bulk_fulfillment', 'return_decision', 'payment_reminder', 'overdue_invoices', 'low_stock', 'daily_sales_summary', 'report_ready')");
                    table.ForeignKey(
                        name: "f_k_notifications_shops_shop_id",
                        column: x => x.shop_id,
                        principalTable: "shops",
                        principalColumn: "shop_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_notifications_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "tenant_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_notifications_users_recipient_user_id",
                        column: x => x.recipient_user_id,
                        principalTable: "users",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "scheduled_job_runs",
                columns: table => new
                {
                    scheduled_job_run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    job_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    run_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    worker_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    duration_ms = table.Column<int>(type: "integer", nullable: true),
                    items_processed = table.Column<int>(type: "integer", nullable: true),
                    error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_scheduled_job_runs", x => x.scheduled_job_run_id);
                    table.CheckConstraint("ck_scheduled_job_runs_status", "status IN ('running', 'succeeded', 'failed')");
                });

            migrationBuilder.CreateTable(
                name: "worker_instances",
                columns: table => new
                {
                    worker_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    host_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    process_id = table.Column<int>(type: "integer", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_worker_instances", x => x.worker_id);
                });

            migrationBuilder.InsertData(
                table: "permissions",
                columns: new[] { "permission_id", "created_at", "permission_code", "permission_name" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-000000000169"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "background_jobs.view", "background_jobs view" },
                    { new Guid("00000000-0000-0000-0000-000000000170"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "background_jobs.manage", "background_jobs manage" },
                    { new Guid("00000000-0000-0000-0000-000000000171"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "system.monitor", "system monitor" }
                });

            migrationBuilder.InsertData(
                table: "role_permissions",
                columns: new[] { "role_permission_id", "permission_id", "role_id" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-000000001068"), new Guid("00000000-0000-0000-0000-000000000169"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001069"), new Guid("00000000-0000-0000-0000-000000000170"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001070"), new Guid("00000000-0000-0000-0000-000000000171"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001168"), new Guid("00000000-0000-0000-0000-000000000169"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001169"), new Guid("00000000-0000-0000-0000-000000000170"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001268"), new Guid("00000000-0000-0000-0000-000000000169"), new Guid("00000000-0000-0000-0000-000000000003") }
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_report_exports_status",
                table: "report_exports",
                sql: "status IN ('queued','processing','completed','failed','expired')");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_claimable",
                table: "outbox_messages",
                columns: new[] { "status", "next_attempt_at" },
                filter: "status IN ('pending', 'failed', 'processing')");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_tenant_status",
                table: "outbox_messages",
                columns: new[] { "tenant_id", "status", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ux_outbox_messages_idempotency",
                table: "outbox_messages",
                columns: new[] { "tenant_id", "idempotency_key" },
                unique: true,
                filter: "idempotency_key IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_outbox_messages_status",
                table: "outbox_messages",
                sql: "status IN ('pending', 'processing', 'processed', 'failed', 'dead_letter')");

            migrationBuilder.CreateIndex(
                name: "i_x_email_messages_shop_id",
                table: "email_messages",
                column: "shop_id");

            migrationBuilder.CreateIndex(
                name: "ix_email_messages_status",
                table: "email_messages",
                columns: new[] { "tenant_id", "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ux_email_messages_source",
                table: "email_messages",
                columns: new[] { "tenant_id", "source_key", "recipient_email" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "i_x_notification_preferences_shop_id",
                table: "notification_preferences",
                column: "shop_id");

            migrationBuilder.CreateIndex(
                name: "ux_notification_preferences_category",
                table: "notification_preferences",
                columns: new[] { "tenant_id", "shop_id", "category" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "i_x_notifications_recipient_user_id",
                table: "notifications",
                column: "recipient_user_id");

            migrationBuilder.CreateIndex(
                name: "i_x_notifications_shop_id",
                table: "notifications",
                column: "shop_id");

            migrationBuilder.CreateIndex(
                name: "ix_notifications_inbox",
                table: "notifications",
                columns: new[] { "tenant_id", "shop_id", "recipient_user_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_notifications_unread",
                table: "notifications",
                columns: new[] { "tenant_id", "recipient_user_id" },
                filter: "read_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_notifications_source",
                table: "notifications",
                columns: new[] { "tenant_id", "recipient_user_id", "source_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_scheduled_job_runs_recent",
                table: "scheduled_job_runs",
                columns: new[] { "job_name", "started_at" });

            migrationBuilder.CreateIndex(
                name: "ux_scheduled_job_runs_period",
                table: "scheduled_job_runs",
                columns: new[] { "job_name", "run_key" },
                unique: true);

            migrationBuilder.Sql("""
                -- Messages processed before this migration keep their history.
                UPDATE outbox_messages SET status = 'processed' WHERE processed_at IS NOT NULL;

                ALTER TABLE notifications ENABLE ROW LEVEL SECURITY;
                ALTER TABLE notifications FORCE ROW LEVEL SECURITY;
                CREATE POLICY notifications_isolation ON notifications
                    USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE notification_preferences ENABLE ROW LEVEL SECURITY;
                ALTER TABLE notification_preferences FORCE ROW LEVEL SECURITY;
                CREATE POLICY notification_preferences_isolation ON notification_preferences
                    USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE email_messages ENABLE ROW LEVEL SECURITY;
                ALTER TABLE email_messages FORCE ROW LEVEL SECURITY;
                CREATE POLICY email_messages_isolation ON email_messages
                    USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());

                DROP FUNCTION IF EXISTS outbox_fail(uuid, text);
                DROP FUNCTION IF EXISTS outbox_complete(uuid);
                DROP FUNCTION IF EXISTS outbox_claim(integer);

                -- Claims due messages for one worker under a lease. Pending and failed messages whose retry time has come
                -- are claimed, and so are processing messages whose lease ran out (their worker stopped or crashed).
                -- A message whose lease ran out after its last allowed attempt is dead-lettered instead.
                CREATE FUNCTION outbox_claim(p_batch_size integer, p_worker_id text, p_lease_seconds integer, p_max_attempts integer)
                RETURNS SETOF outbox_messages
                LANGUAGE plpgsql SECURITY DEFINER SET search_path = public AS $$
                BEGIN
                    UPDATE outbox_messages
                    SET status = 'dead_letter', dead_lettered_at = now(), locked_by = NULL, locked_until = NULL,
                        last_error = coalesce(last_error, 'The lease expired before the message was completed.')
                    WHERE status = 'processing' AND locked_until < now() AND attempts >= p_max_attempts;

                    RETURN QUERY
                    UPDATE outbox_messages m
                    SET status = 'processing', attempts = m.attempts + 1, locked_by = p_worker_id,
                        locked_until = now() + make_interval(secs => p_lease_seconds), last_attempt_at = now()
                    WHERE m.outbox_message_id IN (
                        SELECT o.outbox_message_id FROM outbox_messages o
                        WHERE (o.status IN ('pending', 'failed') AND (o.next_attempt_at IS NULL OR o.next_attempt_at <= now()))
                           OR (o.status = 'processing' AND o.locked_until < now())
                        ORDER BY o.occurred_at
                        LIMIT p_batch_size
                        FOR UPDATE SKIP LOCKED)
                    RETURNING m.*;
                END $$;

                -- Completes a message, but only for the worker that still holds its lease.
                CREATE FUNCTION outbox_complete(p_message_id uuid, p_worker_id text, p_duration_ms integer) RETURNS boolean
                LANGUAGE plpgsql SECURITY DEFINER SET search_path = public AS $$
                DECLARE affected integer;
                BEGIN
                    UPDATE outbox_messages
                    SET status = 'processed', processed_at = now(), last_error = NULL, locked_by = NULL, locked_until = NULL,
                        duration_ms = p_duration_ms
                    WHERE outbox_message_id = p_message_id AND status = 'processing' AND locked_by = p_worker_id;
                    GET DIAGNOSTICS affected = ROW_COUNT;
                    RETURN affected > 0;
                END $$;

                -- Records a failure: retried after base * 2^(attempt - 1) seconds (capped), or dead-lettered at the limit.
                CREATE FUNCTION outbox_fail(p_message_id uuid, p_worker_id text, p_failure text, p_max_attempts integer,
                    p_base_delay_seconds integer, p_max_delay_seconds integer) RETURNS text
                LANGUAGE plpgsql SECURITY DEFINER SET search_path = public AS $$
                DECLARE result text;
                BEGIN
                    UPDATE outbox_messages
                    SET status = CASE WHEN attempts >= p_max_attempts THEN 'dead_letter' ELSE 'failed' END,
                        dead_lettered_at = CASE WHEN attempts >= p_max_attempts THEN now() END,
                        next_attempt_at = CASE WHEN attempts >= p_max_attempts THEN NULL
                            ELSE now() + make_interval(secs => least(p_max_delay_seconds::double precision,
                                p_base_delay_seconds * power(2::double precision, greatest(attempts - 1, 0)))) END,
                        last_error = left(p_failure, 2000), locked_by = NULL, locked_until = NULL
                    WHERE outbox_message_id = p_message_id AND status = 'processing' AND locked_by = p_worker_id
                    RETURNING status INTO result;
                    RETURN result;
                END $$;

                -- Queue totals across tenants for the system monitor (no tenant data, counts only).
                CREATE FUNCTION outbox_stats()
                RETURNS TABLE (status text, event_type text, message_count integer, oldest timestamptz, max_attempts integer)
                LANGUAGE sql STABLE SECURITY DEFINER SET search_path = public AS $$
                    SELECT o.status::text, o.event_type::text, count(*)::integer, min(o.occurred_at), max(o.attempts)::integer
                    FROM outbox_messages o
                    WHERE o.status <> 'processed' OR o.processed_at > now() - interval '24 hours'
                    GROUP BY o.status, o.event_type;
                $$;

                -- The shops scheduled jobs work on: active shops of active tenants, with their time zone.
                CREATE FUNCTION worker_active_shops()
                RETURNS TABLE (tenant_id uuid, shop_id uuid, time_zone text)
                LANGUAGE sql STABLE SECURITY DEFINER SET search_path = public AS $$
                    SELECT s.tenant_id, s.shop_id, coalesce(ss.time_zone, t.timezone)::text
                    FROM shops s
                    JOIN tenants t ON t.tenant_id = s.tenant_id
                    LEFT JOIN shop_settings ss ON ss.tenant_id = s.tenant_id AND ss.shop_id = s.shop_id
                    WHERE s.is_active AND t.tenant_status = 'active'
                    ORDER BY s.tenant_id, s.shop_id;
                $$;

                -- Deletes operational data past its retention; returns the number of rows removed. Business records are never touched.
                CREATE FUNCTION cleanup_expired_data(p_processed_outbox_days integer, p_dead_letter_days integer, p_read_notification_days integer,
                    p_unread_notification_days integer, p_email_days integer, p_job_run_days integer, p_auth_token_days integer) RETURNS integer
                LANGUAGE plpgsql SECURITY DEFINER SET search_path = public AS $$
                DECLARE total integer := 0; affected integer;
                BEGIN
                    DELETE FROM outbox_messages WHERE status = 'processed' AND processed_at < now() - make_interval(days => p_processed_outbox_days);
                    GET DIAGNOSTICS affected = ROW_COUNT; total := total + affected;
                    DELETE FROM outbox_messages WHERE status = 'dead_letter' AND dead_lettered_at < now() - make_interval(days => p_dead_letter_days);
                    GET DIAGNOSTICS affected = ROW_COUNT; total := total + affected;
                    DELETE FROM notifications WHERE read_at IS NOT NULL AND read_at < now() - make_interval(days => p_read_notification_days);
                    GET DIAGNOSTICS affected = ROW_COUNT; total := total + affected;
                    DELETE FROM notifications WHERE created_at < now() - make_interval(days => p_unread_notification_days);
                    GET DIAGNOSTICS affected = ROW_COUNT; total := total + affected;
                    DELETE FROM email_messages WHERE status <> 'pending' AND created_at < now() - make_interval(days => p_email_days);
                    GET DIAGNOSTICS affected = ROW_COUNT; total := total + affected;
                    DELETE FROM scheduled_job_runs WHERE status <> 'running' AND started_at < now() - make_interval(days => p_job_run_days);
                    GET DIAGNOSTICS affected = ROW_COUNT; total := total + affected;
                    DELETE FROM refresh_tokens WHERE expires_at < now() - make_interval(days => p_auth_token_days)
                        OR revoked_at < now() - make_interval(days => p_auth_token_days);
                    GET DIAGNOSTICS affected = ROW_COUNT; total := total + affected;
                    DELETE FROM password_reset_tokens WHERE expires_at < now() - make_interval(days => p_auth_token_days);
                    GET DIAGNOSTICS affected = ROW_COUNT; total := total + affected;
                    DELETE FROM email_verification_tokens WHERE expires_at < now() - make_interval(days => p_auth_token_days);
                    GET DIAGNOSTICS affected = ROW_COUNT; total := total + affected;
                    DELETE FROM worker_instances WHERE last_seen_at < now() - interval '1 day';
                    GET DIAGNOSTICS affected = ROW_COUNT; total := total + affected;
                    RETURN total;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION IF EXISTS cleanup_expired_data(integer, integer, integer, integer, integer, integer, integer);
                DROP FUNCTION IF EXISTS worker_active_shops();
                DROP FUNCTION IF EXISTS outbox_stats();
                DROP FUNCTION IF EXISTS outbox_fail(uuid, text, text, integer, integer, integer);
                DROP FUNCTION IF EXISTS outbox_complete(uuid, text, integer);
                DROP FUNCTION IF EXISTS outbox_claim(integer, text, integer, integer);

                CREATE FUNCTION outbox_claim(batch_size integer) RETURNS SETOF outbox_messages
                LANGUAGE sql SECURITY DEFINER SET search_path = public AS $$
                    UPDATE outbox_messages
                    SET attempts = attempts + 1, next_attempt_at = now() + interval '5 minutes'
                    WHERE outbox_message_id IN (
                        SELECT outbox_message_id FROM outbox_messages
                        WHERE processed_at IS NULL AND (next_attempt_at IS NULL OR next_attempt_at <= now())
                        ORDER BY occurred_at
                        LIMIT batch_size
                        FOR UPDATE SKIP LOCKED)
                    RETURNING *;
                $$;
                CREATE FUNCTION outbox_complete(message_id uuid) RETURNS void
                LANGUAGE sql SECURITY DEFINER SET search_path = public AS $$
                    UPDATE outbox_messages SET processed_at = now(), last_error = NULL WHERE outbox_message_id = message_id;
                $$;
                CREATE FUNCTION outbox_fail(message_id uuid, failure text) RETURNS void
                LANGUAGE sql SECURITY DEFINER SET search_path = public AS $$
                    UPDATE outbox_messages
                    SET last_error = left(failure, 2000), next_attempt_at = now() + least(attempts, 30) * interval '1 minute'
                    WHERE outbox_message_id = message_id;
                $$;
                UPDATE report_exports SET status = 'failed' WHERE status = 'expired';
                """);

            migrationBuilder.DropTable(
                name: "email_messages");

            migrationBuilder.DropTable(
                name: "notification_preferences");

            migrationBuilder.DropTable(
                name: "notifications");

            migrationBuilder.DropTable(
                name: "scheduled_job_runs");

            migrationBuilder.DropTable(
                name: "worker_instances");

            migrationBuilder.DropCheckConstraint(
                name: "ck_report_exports_status",
                table: "report_exports");

            migrationBuilder.DropIndex(
                name: "ix_outbox_messages_claimable",
                table: "outbox_messages");

            migrationBuilder.DropIndex(
                name: "ix_outbox_messages_tenant_status",
                table: "outbox_messages");

            migrationBuilder.DropIndex(
                name: "ux_outbox_messages_idempotency",
                table: "outbox_messages");

            migrationBuilder.DropCheckConstraint(
                name: "ck_outbox_messages_status",
                table: "outbox_messages");

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001068"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001069"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001070"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001168"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001169"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001268"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000169"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000170"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000171"));

            migrationBuilder.DropColumn(
                name: "dead_lettered_at",
                table: "outbox_messages");

            migrationBuilder.DropColumn(
                name: "duration_ms",
                table: "outbox_messages");

            migrationBuilder.DropColumn(
                name: "idempotency_key",
                table: "outbox_messages");

            migrationBuilder.DropColumn(
                name: "last_attempt_at",
                table: "outbox_messages");

            migrationBuilder.DropColumn(
                name: "locked_by",
                table: "outbox_messages");

            migrationBuilder.DropColumn(
                name: "locked_until",
                table: "outbox_messages");

            migrationBuilder.DropColumn(
                name: "status",
                table: "outbox_messages");

            migrationBuilder.AddCheckConstraint(
                name: "ck_report_exports_status",
                table: "report_exports",
                sql: "status IN ('queued','processing','completed','failed')");

            migrationBuilder.CreateIndex(
                name: "i_x_outbox_messages_tenant_id",
                table: "outbox_messages",
                column: "tenant_id");
        }
    }
}
