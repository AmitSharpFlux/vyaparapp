#pragma warning disable CA1861
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Vyapar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddShopProfileAndBusinessSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "description",
                table: "shops",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "legal_business_name",
                table: "shops",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "logo_storage_key",
                table: "shops",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "owner_name",
                table: "shops",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "pan_number",
                table: "shops",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "allow_negative_stock",
                table: "shop_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "allow_partial_fulfillment",
                table: "shop_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "currency_code",
                table: "shop_settings",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "date_format",
                table: "shop_settings",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "default_payment_terms_days",
                table: "shop_settings",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "display_name",
                table: "shop_settings",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "invoice_footer_text",
                table: "shop_settings",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "order_price_lock_mode",
                table: "shop_settings",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "at_confirmation");

            migrationBuilder.AddColumn<bool>(
                name: "require_order_confirmation",
                table: "shop_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "show_logo_on_invoice",
                table: "shop_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "time_zone",
                table: "shop_settings",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.InsertData(
                table: "permissions",
                columns: new[] { "permission_id", "created_at", "permission_code", "permission_name" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-000000000127"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "shops.view", "shops view" },
                    { new Guid("00000000-0000-0000-0000-000000000128"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "shops.manage", "shops manage" }
                });

            migrationBuilder.InsertData(
                table: "role_permissions",
                columns: new[] { "role_permission_id", "permission_id", "role_id" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-000000001026"), new Guid("00000000-0000-0000-0000-000000000127"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001027"), new Guid("00000000-0000-0000-0000-000000000128"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001126"), new Guid("00000000-0000-0000-0000-000000000127"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001127"), new Guid("00000000-0000-0000-0000-000000000128"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001226"), new Guid("00000000-0000-0000-0000-000000000127"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001326"), new Guid("00000000-0000-0000-0000-000000000127"), new Guid("00000000-0000-0000-0000-000000000004") },
                    { new Guid("00000000-0000-0000-0000-000000001426"), new Guid("00000000-0000-0000-0000-000000000127"), new Guid("00000000-0000-0000-0000-000000000005") },
                    { new Guid("00000000-0000-0000-0000-000000001526"), new Guid("00000000-0000-0000-0000-000000000127"), new Guid("00000000-0000-0000-0000-000000000006") }
                });

            migrationBuilder.CreateIndex(
                name: "ix_shops_tenant_id_is_active",
                table: "shops",
                columns: new[] { "tenant_id", "is_active" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_shops_default_is_active",
                table: "shops",
                sql: "NOT is_default OR is_active");

            migrationBuilder.AddCheckConstraint(
                name: "ck_shop_settings_default_tax_mode",
                table: "shop_settings",
                sql: "default_tax_mode IS NULL OR default_tax_mode IN ('inclusive', 'exclusive')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_shop_settings_invoice_sequence",
                table: "shop_settings",
                sql: "invoice_sequence >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_shop_settings_order_price_lock_mode",
                table: "shop_settings",
                sql: "order_price_lock_mode IN ('at_confirmation', 'at_fulfillment')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_shop_settings_payment_terms",
                table: "shop_settings",
                sql: "default_payment_terms_days BETWEEN 0 AND 365");

            // Backfill general settings for shops created before this migration, inheriting tenant values where present.
            migrationBuilder.Sql("""
                UPDATE shop_settings s SET
                    default_language = COALESCE(s.default_language, t.default_language, 'en'),
                    time_zone = COALESCE(s.time_zone, t.timezone, 'Asia/Kolkata'),
                    currency_code = COALESCE(s.currency_code, t.currency_code, 'INR'),
                    date_format = COALESCE(s.date_format, 'dd/MM/yyyy'),
                    default_tax_mode = COALESCE(s.default_tax_mode, 'exclusive')
                FROM tenants t
                WHERE t.tenant_id = s.tenant_id;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_shops_tenant_id_is_active",
                table: "shops");

            migrationBuilder.DropCheckConstraint(
                name: "ck_shops_default_is_active",
                table: "shops");

            migrationBuilder.DropCheckConstraint(
                name: "ck_shop_settings_default_tax_mode",
                table: "shop_settings");

            migrationBuilder.DropCheckConstraint(
                name: "ck_shop_settings_invoice_sequence",
                table: "shop_settings");

            migrationBuilder.DropCheckConstraint(
                name: "ck_shop_settings_order_price_lock_mode",
                table: "shop_settings");

            migrationBuilder.DropCheckConstraint(
                name: "ck_shop_settings_payment_terms",
                table: "shop_settings");

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001026"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001027"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001126"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001127"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001226"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001326"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001426"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001526"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000127"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000128"));

            migrationBuilder.DropColumn(
                name: "description",
                table: "shops");

            migrationBuilder.DropColumn(
                name: "legal_business_name",
                table: "shops");

            migrationBuilder.DropColumn(
                name: "logo_storage_key",
                table: "shops");

            migrationBuilder.DropColumn(
                name: "owner_name",
                table: "shops");

            migrationBuilder.DropColumn(
                name: "pan_number",
                table: "shops");

            migrationBuilder.DropColumn(
                name: "allow_negative_stock",
                table: "shop_settings");

            migrationBuilder.DropColumn(
                name: "allow_partial_fulfillment",
                table: "shop_settings");

            migrationBuilder.DropColumn(
                name: "currency_code",
                table: "shop_settings");

            migrationBuilder.DropColumn(
                name: "date_format",
                table: "shop_settings");

            migrationBuilder.DropColumn(
                name: "default_payment_terms_days",
                table: "shop_settings");

            migrationBuilder.DropColumn(
                name: "display_name",
                table: "shop_settings");

            migrationBuilder.DropColumn(
                name: "invoice_footer_text",
                table: "shop_settings");

            migrationBuilder.DropColumn(
                name: "order_price_lock_mode",
                table: "shop_settings");

            migrationBuilder.DropColumn(
                name: "require_order_confirmation",
                table: "shop_settings");

            migrationBuilder.DropColumn(
                name: "show_logo_on_invoice",
                table: "shop_settings");

            migrationBuilder.DropColumn(
                name: "time_zone",
                table: "shop_settings");
        }
    }
}
