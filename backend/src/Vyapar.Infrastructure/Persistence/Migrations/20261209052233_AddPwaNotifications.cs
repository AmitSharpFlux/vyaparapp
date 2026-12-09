using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
#pragma warning disable CA1861

namespace Vyapar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPwaNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_notifications_category",
                table: "notifications");

            migrationBuilder.DropCheckConstraint(
                name: "ck_notification_preferences_category",
                table: "notification_preferences");

            migrationBuilder.DropCheckConstraint(
                name: "ck_email_messages_category",
                table: "email_messages");

            migrationBuilder.AddColumn<string>(
                name: "preferred_language",
                table: "users",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "en");

            migrationBuilder.AddColumn<Guid>(
                name: "client_draft_id",
                table: "orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "push_attempts",
                table: "notifications",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "pushed_at",
                table: "notifications",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "push_enabled",
                table: "notification_preferences",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.CreateTable(
                name: "push_subscriptions",
                columns: table => new
                {
                    token = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_agent = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    language = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_push_subscriptions", x => x.token);
                    table.ForeignKey(
                        name: "f_k_push_subscriptions_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "tenant_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "f_k_push_subscriptions_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_users_preferred_language",
                table: "users",
                sql: "preferred_language IN ('en','hi','mr')");

            migrationBuilder.CreateIndex(
                name: "ux_orders_client_draft",
                table: "orders",
                columns: new[] { "tenant_id", "client_draft_id" },
                unique: true,
                filter: "client_draft_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_notifications_push_pending",
                table: "notifications",
                columns: new[] { "tenant_id", "source_key" },
                filter: "pushed_at IS NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notifications_category",
                table: "notifications",
                sql: "category IN ('order_status', 'bulk_fulfillment', 'return_decision', 'payment_received', 'payment_reminder', 'overdue_invoices', 'low_stock', 'daily_sales_summary', 'report_ready', 'announcement')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notification_preferences_category",
                table: "notification_preferences",
                sql: "category IN ('order_status', 'bulk_fulfillment', 'return_decision', 'payment_received', 'payment_reminder', 'overdue_invoices', 'low_stock', 'daily_sales_summary', 'report_ready', 'announcement')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_email_messages_category",
                table: "email_messages",
                sql: "category IN ('order_status', 'bulk_fulfillment', 'return_decision', 'payment_received', 'payment_reminder', 'overdue_invoices', 'low_stock', 'daily_sales_summary', 'report_ready', 'announcement')");

            migrationBuilder.CreateIndex(
                name: "i_x_push_subscriptions_user_id",
                table: "push_subscriptions",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_push_subscriptions_user",
                table: "push_subscriptions",
                columns: new[] { "tenant_id", "user_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "push_subscriptions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_users_preferred_language",
                table: "users");

            migrationBuilder.DropIndex(
                name: "ux_orders_client_draft",
                table: "orders");

            migrationBuilder.DropIndex(
                name: "ix_notifications_push_pending",
                table: "notifications");

            migrationBuilder.DropCheckConstraint(
                name: "ck_notifications_category",
                table: "notifications");

            migrationBuilder.DropCheckConstraint(
                name: "ck_notification_preferences_category",
                table: "notification_preferences");

            migrationBuilder.DropCheckConstraint(
                name: "ck_email_messages_category",
                table: "email_messages");

            migrationBuilder.DropColumn(
                name: "preferred_language",
                table: "users");

            migrationBuilder.DropColumn(
                name: "client_draft_id",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "push_attempts",
                table: "notifications");

            migrationBuilder.DropColumn(
                name: "pushed_at",
                table: "notifications");

            migrationBuilder.DropColumn(
                name: "push_enabled",
                table: "notification_preferences");

            // Rows of the two new categories cannot satisfy the old constraints.
            migrationBuilder.Sql("DELETE FROM notifications WHERE category IN ('payment_received', 'announcement');");
            migrationBuilder.Sql("DELETE FROM notification_preferences WHERE category IN ('payment_received', 'announcement');");
            migrationBuilder.Sql("DELETE FROM email_messages WHERE category IN ('payment_received', 'announcement');");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notifications_category",
                table: "notifications",
                sql: "category IN ('order_status', 'bulk_fulfillment', 'return_decision', 'payment_reminder', 'overdue_invoices', 'low_stock', 'daily_sales_summary', 'report_ready')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notification_preferences_category",
                table: "notification_preferences",
                sql: "category IN ('order_status', 'bulk_fulfillment', 'return_decision', 'payment_reminder', 'overdue_invoices', 'low_stock', 'daily_sales_summary', 'report_ready')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_email_messages_category",
                table: "email_messages",
                sql: "category IN ('order_status', 'bulk_fulfillment', 'return_decision', 'payment_reminder', 'overdue_invoices', 'low_stock', 'daily_sales_summary', 'report_ready')");
        }
    }
}
