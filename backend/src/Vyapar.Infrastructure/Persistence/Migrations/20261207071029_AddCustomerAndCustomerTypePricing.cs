#pragma warning disable CA1861 // EF-generated migration arrays
﻿using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Vyapar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerAndCustomerTypePricing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_customer_shop_mappings_customer_shop",
                table: "customer_shop_mappings");

            migrationBuilder.AddUniqueConstraint(
                name: "a_k_price_lists_tenant_id_shop_id_price_list_id",
                table: "price_lists",
                columns: new[] { "tenant_id", "shop_id", "price_list_id" });

            migrationBuilder.AddUniqueConstraint(
                name: "ux_customer_shop_mappings_customer_shop",
                table: "customer_shop_mappings",
                columns: new[] { "tenant_id", "customer_id", "shop_id" });

            migrationBuilder.CreateTable(
                name: "customer_price_list_assignments",
                columns: table => new
                {
                    customer_price_list_assignment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    price_list_id = table.Column<Guid>(type: "uuid", nullable: false),
                    effective_from = table.Column<DateOnly>(type: "date", nullable: false),
                    effective_to = table.Column<DateOnly>(type: "date", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_customer_price_list_assignments", x => x.customer_price_list_assignment_id);
                    table.CheckConstraint("ck_customer_price_list_assignments_dates", "effective_to IS NULL OR effective_to >= effective_from");
                    table.ForeignKey(
                        name: "fk_customer_price_list_assignments_customer_shop",
                        columns: x => new { x.tenant_id, x.customer_id, x.shop_id },
                        principalTable: "customer_shop_mappings",
                        principalColumns: new[] { "tenant_id", "customer_id", "shop_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_customer_price_list_assignments_price_list",
                        columns: x => new { x.tenant_id, x.shop_id, x.price_list_id },
                        principalTable: "price_lists",
                        principalColumns: new[] { "tenant_id", "shop_id", "price_list_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "customer_pricing_history",
                columns: table => new
                {
                    customer_pricing_history_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rule_kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    rule_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    customer_type_id = table.Column<Guid>(type: "uuid", nullable: true),
                    product_sku_id = table.Column<Guid>(type: "uuid", nullable: true),
                    price_list_id = table.Column<Guid>(type: "uuid", nullable: true),
                    previous_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    new_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    previous_values = table.Column<string>(type: "jsonb", nullable: true),
                    new_values = table.Column<string>(type: "jsonb", nullable: true),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    changed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_customer_pricing_history", x => x.customer_pricing_history_id);
                    table.CheckConstraint("ck_customer_pricing_history_action", "action IN ('created', 'updated', 'deactivated', 'reactivated', 'ended')");
                    table.CheckConstraint("ck_customer_pricing_history_kind", "rule_kind IN ('customer_sku_price', 'customer_type_price', 'price_list_assignment')");
                    table.ForeignKey(
                        name: "fk_customer_pricing_history_shop",
                        columns: x => new { x.tenant_id, x.shop_id },
                        principalTable: "shops",
                        principalColumns: new[] { "tenant_id", "shop_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "customer_sku_prices",
                columns: table => new
                {
                    customer_sku_price_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_sku_id = table.Column<Guid>(type: "uuid", nullable: false),
                    selling_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    currency_code = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    min_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    max_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    effective_from = table.Column<DateOnly>(type: "date", nullable: false),
                    effective_to = table.Column<DateOnly>(type: "date", nullable: true),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_customer_sku_prices", x => x.customer_sku_price_id);
                    table.CheckConstraint("ck_customer_sku_prices_dates", "effective_to IS NULL OR effective_to >= effective_from");
                    table.CheckConstraint("ck_customer_sku_prices_price", "selling_price > 0");
                    table.CheckConstraint("ck_customer_sku_prices_quantities", "(min_quantity IS NULL OR min_quantity > 0) AND (max_quantity IS NULL OR max_quantity >= COALESCE(min_quantity, 0) AND max_quantity > 0)");
                    table.ForeignKey(
                        name: "fk_customer_sku_prices_customer",
                        columns: x => new { x.tenant_id, x.customer_id },
                        principalTable: "customers",
                        principalColumns: new[] { "tenant_id", "customer_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_customer_sku_prices_customer_shop",
                        columns: x => new { x.tenant_id, x.customer_id, x.shop_id },
                        principalTable: "customer_shop_mappings",
                        principalColumns: new[] { "tenant_id", "customer_id", "shop_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_customer_sku_prices_shop",
                        columns: x => new { x.tenant_id, x.shop_id },
                        principalTable: "shops",
                        principalColumns: new[] { "tenant_id", "shop_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_customer_sku_prices_sku",
                        columns: x => new { x.tenant_id, x.product_sku_id },
                        principalTable: "product_skus",
                        principalColumns: new[] { "tenant_id", "product_sku_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "customer_type_sku_prices",
                columns: table => new
                {
                    customer_type_sku_price_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_sku_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rule_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    fixed_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    discount_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    discount_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    currency_code = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    min_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    max_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    priority = table.Column<int>(type: "integer", nullable: false),
                    effective_from = table.Column<DateOnly>(type: "date", nullable: false),
                    effective_to = table.Column<DateOnly>(type: "date", nullable: true),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_customer_type_sku_prices", x => x.customer_type_sku_price_id);
                    table.CheckConstraint("ck_customer_type_sku_prices_dates", "effective_to IS NULL OR effective_to >= effective_from");
                    table.CheckConstraint("ck_customer_type_sku_prices_priority", "priority BETWEEN 1 AND 1000");
                    table.CheckConstraint("ck_customer_type_sku_prices_quantities", "(min_quantity IS NULL OR min_quantity > 0) AND (max_quantity IS NULL OR max_quantity >= COALESCE(min_quantity, 0) AND max_quantity > 0)");
                    table.CheckConstraint("ck_customer_type_sku_prices_rule", "(rule_type = 'fixed_price' AND fixed_price > 0 AND discount_percent IS NULL AND discount_amount IS NULL) OR (rule_type = 'percentage_discount' AND discount_percent > 0 AND discount_percent < 100 AND fixed_price IS NULL AND discount_amount IS NULL) OR (rule_type = 'amount_discount' AND discount_amount > 0 AND fixed_price IS NULL AND discount_percent IS NULL)");
                    table.ForeignKey(
                        name: "f_k_customer_type_sku_prices_customer_types_customer_type_id",
                        column: x => x.customer_type_id,
                        principalTable: "customer_types",
                        principalColumn: "customer_type_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_customer_type_sku_prices_shop",
                        columns: x => new { x.tenant_id, x.shop_id },
                        principalTable: "shops",
                        principalColumns: new[] { "tenant_id", "shop_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_customer_type_sku_prices_sku",
                        columns: x => new { x.tenant_id, x.product_sku_id },
                        principalTable: "product_skus",
                        principalColumns: new[] { "tenant_id", "product_sku_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "permissions",
                columns: new[] { "permission_id", "created_at", "permission_code", "permission_name" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-000000000146"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "customer_pricing.view", "customer_pricing view" },
                    { new Guid("00000000-0000-0000-0000-000000000147"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "customer_pricing.manage", "customer_pricing manage" },
                    { new Guid("00000000-0000-0000-0000-000000000148"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "customer_type_pricing.manage", "customer_type_pricing manage" },
                    { new Guid("00000000-0000-0000-0000-000000000149"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "customer_price_list.assign", "customer_price_list assign" },
                    { new Guid("00000000-0000-0000-0000-000000000150"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "customer_pricing.history.view", "customer_pricing history view" },
                    { new Guid("00000000-0000-0000-0000-000000000151"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "pricing.override", "pricing override" }
                });

            migrationBuilder.InsertData(
                table: "role_permissions",
                columns: new[] { "role_permission_id", "permission_id", "role_id" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-000000001045"), new Guid("00000000-0000-0000-0000-000000000146"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001046"), new Guid("00000000-0000-0000-0000-000000000147"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001047"), new Guid("00000000-0000-0000-0000-000000000148"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001048"), new Guid("00000000-0000-0000-0000-000000000149"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001049"), new Guid("00000000-0000-0000-0000-000000000150"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001050"), new Guid("00000000-0000-0000-0000-000000000151"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001145"), new Guid("00000000-0000-0000-0000-000000000146"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001146"), new Guid("00000000-0000-0000-0000-000000000147"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001147"), new Guid("00000000-0000-0000-0000-000000000148"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001148"), new Guid("00000000-0000-0000-0000-000000000149"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001149"), new Guid("00000000-0000-0000-0000-000000000150"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001150"), new Guid("00000000-0000-0000-0000-000000000151"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001245"), new Guid("00000000-0000-0000-0000-000000000146"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001246"), new Guid("00000000-0000-0000-0000-000000000147"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001247"), new Guid("00000000-0000-0000-0000-000000000148"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001248"), new Guid("00000000-0000-0000-0000-000000000149"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001249"), new Guid("00000000-0000-0000-0000-000000000150"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001250"), new Guid("00000000-0000-0000-0000-000000000151"), new Guid("00000000-0000-0000-0000-000000000003") }
                });

            migrationBuilder.CreateIndex(
                name: "i_x_customer_price_list_assignments_tenant_id_customer_id_shop_~",
                table: "customer_price_list_assignments",
                columns: new[] { "tenant_id", "customer_id", "shop_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_customer_price_list_assignments_tenant_id_shop_id_price_lis~",
                table: "customer_price_list_assignments",
                columns: new[] { "tenant_id", "shop_id", "price_list_id" });

            migrationBuilder.CreateIndex(
                name: "ix_customer_price_list_assignments_customer",
                table: "customer_price_list_assignments",
                columns: new[] { "tenant_id", "shop_id", "customer_id", "effective_from" });

            migrationBuilder.CreateIndex(
                name: "ix_customer_price_list_assignments_price_list",
                table: "customer_price_list_assignments",
                columns: new[] { "tenant_id", "price_list_id" });

            migrationBuilder.CreateIndex(
                name: "ix_customer_pricing_history_customer",
                table: "customer_pricing_history",
                columns: new[] { "tenant_id", "shop_id", "customer_id", "changed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_customer_pricing_history_rule",
                table: "customer_pricing_history",
                columns: new[] { "tenant_id", "rule_id" });

            migrationBuilder.CreateIndex(
                name: "ix_customer_pricing_history_type",
                table: "customer_pricing_history",
                columns: new[] { "tenant_id", "shop_id", "customer_type_id", "changed_at" });

            migrationBuilder.CreateIndex(
                name: "i_x_customer_sku_prices_tenant_id_customer_id_shop_id",
                table: "customer_sku_prices",
                columns: new[] { "tenant_id", "customer_id", "shop_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_customer_sku_prices_tenant_id_product_sku_id",
                table: "customer_sku_prices",
                columns: new[] { "tenant_id", "product_sku_id" });

            migrationBuilder.CreateIndex(
                name: "ix_customer_sku_prices_lookup",
                table: "customer_sku_prices",
                columns: new[] { "tenant_id", "shop_id", "customer_id", "product_sku_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_customer_type_sku_prices_customer_type_id",
                table: "customer_type_sku_prices",
                column: "customer_type_id");

            migrationBuilder.CreateIndex(
                name: "i_x_customer_type_sku_prices_tenant_id_product_sku_id",
                table: "customer_type_sku_prices",
                columns: new[] { "tenant_id", "product_sku_id" });

            migrationBuilder.CreateIndex(
                name: "ix_customer_type_sku_prices_lookup",
                table: "customer_type_sku_prices",
                columns: new[] { "tenant_id", "shop_id", "customer_type_id", "product_sku_id" });

            // No two active rules may apply to the same customer (or customer type at the same priority), SKU,
            // date and quantity; no customer may have two active price-list assignments on one date. Quantity
            // ranges are inclusive, an open minimum is 0 and an open maximum is unbounded.
            migrationBuilder.Sql("""
                ALTER TABLE customer_sku_prices ADD CONSTRAINT ex_customer_sku_prices_no_overlap
                    EXCLUDE USING gist (tenant_id WITH =, shop_id WITH =, customer_id WITH =, product_sku_id WITH =,
                        daterange(effective_from, effective_to, '[]') WITH &&,
                        numrange(COALESCE(min_quantity, 0), max_quantity, '[]') WITH &&)
                    WHERE (is_active) DEFERRABLE INITIALLY IMMEDIATE;
                ALTER TABLE customer_type_sku_prices ADD CONSTRAINT ex_customer_type_sku_prices_no_overlap
                    EXCLUDE USING gist (tenant_id WITH =, shop_id WITH =, customer_type_id WITH =, product_sku_id WITH =, priority WITH =,
                        daterange(effective_from, effective_to, '[]') WITH &&,
                        numrange(COALESCE(min_quantity, 0), max_quantity, '[]') WITH &&)
                    WHERE (is_active) DEFERRABLE INITIALLY IMMEDIATE;
                ALTER TABLE customer_price_list_assignments ADD CONSTRAINT ex_customer_price_list_assignments_no_overlap
                    EXCLUDE USING gist (tenant_id WITH =, shop_id WITH =, customer_id WITH =, daterange(effective_from, effective_to, '[]') WITH &&)
                    WHERE (is_active) DEFERRABLE INITIALLY IMMEDIATE;
                """);

            migrationBuilder.Sql("""
                CREATE FUNCTION prevent_customer_pricing_history_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'customer_pricing_history is append-only' USING ERRCODE = 'restrict_violation';
                END $$;
                CREATE TRIGGER trg_customer_pricing_history_append_only BEFORE UPDATE OR DELETE ON customer_pricing_history
                    FOR EACH ROW EXECUTE FUNCTION prevent_customer_pricing_history_change();
                CREATE TRIGGER trg_customer_pricing_history_no_truncate BEFORE TRUNCATE ON customer_pricing_history
                    FOR EACH STATEMENT EXECUTE FUNCTION prevent_customer_pricing_history_change();
                """);

            migrationBuilder.Sql("""
                ALTER TABLE customer_sku_prices ENABLE ROW LEVEL SECURITY; ALTER TABLE customer_sku_prices FORCE ROW LEVEL SECURITY;
                CREATE POLICY customer_sku_prices_isolation ON customer_sku_prices USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE customer_type_sku_prices ENABLE ROW LEVEL SECURITY; ALTER TABLE customer_type_sku_prices FORCE ROW LEVEL SECURITY;
                CREATE POLICY customer_type_sku_prices_isolation ON customer_type_sku_prices USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE customer_price_list_assignments ENABLE ROW LEVEL SECURITY; ALTER TABLE customer_price_list_assignments FORCE ROW LEVEL SECURITY;
                CREATE POLICY customer_price_list_assignments_isolation ON customer_price_list_assignments USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE customer_pricing_history ENABLE ROW LEVEL SECURITY; ALTER TABLE customer_pricing_history FORCE ROW LEVEL SECURITY;
                CREATE POLICY customer_pricing_history_read ON customer_pricing_history FOR SELECT USING (tenant_id = current_tenant_id());
                CREATE POLICY customer_pricing_history_append ON customer_pricing_history FOR INSERT WITH CHECK (tenant_id = current_tenant_id());
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_customer_pricing_history_append_only ON customer_pricing_history; DROP TRIGGER IF EXISTS trg_customer_pricing_history_no_truncate ON customer_pricing_history; DROP FUNCTION IF EXISTS prevent_customer_pricing_history_change();");
            migrationBuilder.DropTable(
                name: "customer_price_list_assignments");

            migrationBuilder.DropTable(
                name: "customer_pricing_history");

            migrationBuilder.DropTable(
                name: "customer_sku_prices");

            migrationBuilder.DropTable(
                name: "customer_type_sku_prices");

            migrationBuilder.DropUniqueConstraint(
                name: "a_k_price_lists_tenant_id_shop_id_price_list_id",
                table: "price_lists");

            migrationBuilder.DropUniqueConstraint(
                name: "ux_customer_shop_mappings_customer_shop",
                table: "customer_shop_mappings");

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001045"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001046"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001047"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001048"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001049"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001050"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001145"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001146"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001147"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001148"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001149"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001150"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001245"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001246"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001247"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001248"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001249"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001250"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000146"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000147"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000148"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000149"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000150"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000151"));

            migrationBuilder.CreateIndex(
                name: "ux_customer_shop_mappings_customer_shop",
                table: "customer_shop_mappings",
                columns: new[] { "tenant_id", "customer_id", "shop_id" },
                unique: true);
        }
    }
}
