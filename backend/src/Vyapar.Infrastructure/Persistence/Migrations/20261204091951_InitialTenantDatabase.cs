#pragma warning disable CA1861
using System;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vyapar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialTenantDatabase : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "tenants",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    business_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    legal_business_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    mobile_number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    business_address = table.Column<string>(type: "text", nullable: true),
                    gst_number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    default_language = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    currency_code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false, defaultValue: "INR"),
                    timezone = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    tenant_status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_tenants", x => x.tenant_id);
                });

            migrationBuilder.CreateTable(
                name: "users",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    full_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    mobile_number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    password_hash = table.Column<string>(type: "text", nullable: true),
                    is_email_verified = table.Column<bool>(type: "boolean", nullable: false),
                    is_mobile_verified = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_users", x => x.user_id);
                    table.CheckConstraint("ck_users_contact_required", "email IS NOT NULL OR mobile_number IS NOT NULL");
                });

            migrationBuilder.CreateTable(
                name: "shops",
                columns: table => new
                {
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    shop_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    shop_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    phone_number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    gst_number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    address = table.Column<string>(type: "text", nullable: true),
                    city = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    state = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    pincode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    country = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    is_default = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_shops", x => x.shop_id);
                    table.UniqueConstraint("a_k_shops_tenant_id_shop_id", x => new { x.tenant_id, x.shop_id });
                    table.ForeignKey(
                        name: "f_k_shops_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "tenant_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tenant_users",
                columns: table => new
                {
                    tenant_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    membership_status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    joined_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_tenant_users", x => x.tenant_user_id);
                    table.ForeignKey(
                        name: "f_k_tenant_users_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "tenant_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_tenant_users_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "shop_settings",
                columns: table => new
                {
                    shop_setting_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    default_language = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    supported_languages = table.Column<JsonDocument>(type: "jsonb", nullable: false),
                    inventory_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    gst_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    default_tax_mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    invoice_prefix = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    invoice_sequence = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_shop_settings", x => x.shop_setting_id);
                    table.ForeignKey(
                        name: "f_k_shop_settings_shops_tenant_id_shop_id",
                        columns: x => new { x.tenant_id, x.shop_id },
                        principalTable: "shops",
                        principalColumns: new[] { "tenant_id", "shop_id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "i_x_shop_settings_tenant_id_shop_id",
                table: "shop_settings",
                columns: new[] { "tenant_id", "shop_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "i_x_shops_tenant_id_shop_code",
                table: "shops",
                columns: new[] { "tenant_id", "shop_code" },
                unique: true,
                filter: "shop_code IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_shops_default_per_tenant",
                table: "shops",
                column: "tenant_id",
                unique: true,
                filter: "is_default");

            migrationBuilder.CreateIndex(
                name: "i_x_tenant_users_user_id",
                table: "tenant_users",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ux_tenant_users_active_membership",
                table: "tenant_users",
                columns: new[] { "tenant_id", "user_id" },
                unique: true,
                filter: "membership_status = 'active'");

            migrationBuilder.CreateIndex(
                name: "ux_tenants_tenant_code",
                table: "tenants",
                column: "tenant_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "i_x_users_email",
                table: "users",
                column: "email",
                unique: true,
                filter: "email IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "i_x_users_mobile_number",
                table: "users",
                column: "mobile_number",
                unique: true,
                filter: "mobile_number IS NOT NULL");
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION current_tenant_id() RETURNS uuid
                LANGUAGE sql STABLE AS $$ SELECT NULLIF(current_setting('app.current_tenant_id', true), '')::uuid $$;
                CREATE OR REPLACE FUNCTION current_app_user_id() RETURNS uuid
                LANGUAGE sql STABLE AS $$ SELECT NULLIF(current_setting('app.current_user_id', true), '')::uuid $$;
                ALTER TABLE tenants ENABLE ROW LEVEL SECURITY; ALTER TABLE tenants FORCE ROW LEVEL SECURITY;
                ALTER TABLE tenant_users ENABLE ROW LEVEL SECURITY; ALTER TABLE tenant_users FORCE ROW LEVEL SECURITY;
                ALTER TABLE shops ENABLE ROW LEVEL SECURITY; ALTER TABLE shops FORCE ROW LEVEL SECURITY;
                ALTER TABLE shop_settings ENABLE ROW LEVEL SECURITY; ALTER TABLE shop_settings FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenants_isolation ON tenants USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                CREATE POLICY tenant_users_isolation ON tenant_users USING (tenant_id = current_tenant_id() OR user_id = current_app_user_id()) WITH CHECK (tenant_id = current_tenant_id());
                CREATE POLICY shops_isolation ON shops USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                CREATE POLICY shop_settings_isolation ON shop_settings USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "shop_settings");

            migrationBuilder.DropTable(
                name: "tenant_users");

            migrationBuilder.DropTable(
                name: "shops");

            migrationBuilder.DropTable(
                name: "users");

            migrationBuilder.DropTable(
                name: "tenants");

            migrationBuilder.Sql("DROP FUNCTION IF EXISTS current_app_user_id(); DROP FUNCTION IF EXISTS current_tenant_id();");
        }
    }
}






