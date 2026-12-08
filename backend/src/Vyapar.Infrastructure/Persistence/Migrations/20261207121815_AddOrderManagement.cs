using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional
#pragma warning disable CA1861 // Generated migration reuses constant column arrays

namespace Vyapar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "order_number_prefix",
                table: "shop_settings",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "ORD-");

            migrationBuilder.CreateTable(
                name: "order_number_sequences",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    last_value = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_order_number_sequences", x => new { x.tenant_id, x.shop_id });
                    table.CheckConstraint("ck_order_number_sequences_last_value", "last_value >= 0");
                    table.ForeignKey(
                        name: "f_k_order_number_sequences_shops_tenant_id_shop_id",
                        columns: x => new { x.tenant_id, x.shop_id },
                        principalTable: "shops",
                        principalColumns: new[] { "tenant_id", "shop_id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "orders",
                columns: table => new
                {
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    fulfillment_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    delivery_address_snapshot = table.Column<string>(type: "jsonb", nullable: true),
                    place_of_supply_state = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    subtotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    taxable_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    grand_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    payment_status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    confirmed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    prices_locked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancelled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancellation_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_orders", x => x.order_id);
                    table.UniqueConstraint("a_k_orders_tenant_id_shop_id_order_id", x => new { x.tenant_id, x.shop_id, x.order_id });
                    table.CheckConstraint("ck_orders_amounts", "subtotal >= 0 AND discount_amount >= 0 AND taxable_amount >= 0 AND tax_amount >= 0 AND grand_total >= 0");
                    table.CheckConstraint("ck_orders_fulfillment_type", "fulfillment_type IN ('delivery','collection')");
                    table.CheckConstraint("ck_orders_payment_status", "payment_status IN ('unpaid','partially_paid','paid','refunded')");
                    table.CheckConstraint("ck_orders_status", "status IN ('draft','pending_confirmation','confirmed','processing','ready_for_collection','completed','cancelled')");
                    table.ForeignKey(
                        name: "f_k_orders_customer_shop_mappings_tenant_id_customer_id_shop_id",
                        columns: x => new { x.tenant_id, x.customer_id, x.shop_id },
                        principalTable: "customer_shop_mappings",
                        principalColumns: new[] { "tenant_id", "customer_id", "shop_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_orders_shops_tenant_id_shop_id",
                        columns: x => new { x.tenant_id, x.shop_id },
                        principalTable: "shops",
                        principalColumns: new[] { "tenant_id", "shop_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "order_items",
                columns: table => new
                {
                    order_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_sku_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_name_snapshot = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    sku_code_snapshot = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    variant_snapshot = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    packaging_snapshot = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    unit_name_snapshot = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    base_unit_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    override_unit_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    manual_discount_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    adjustment_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    discount_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    taxable_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    cgst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    sgst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    igst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    final_line_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    pricing_source = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    price_snapshot_json = table.Column<string>(type: "jsonb", nullable: true),
                    tax_snapshot_json = table.Column<string>(type: "jsonb", nullable: true),
                    price_locked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_order_items", x => x.order_item_id);
                    table.UniqueConstraint("a_k_order_items_tenant_id_shop_id_order_id_order_item_id", x => new { x.tenant_id, x.shop_id, x.order_id, x.order_item_id });
                    table.CheckConstraint("ck_order_items_amounts", "base_unit_price >= 0 AND unit_price >= 0 AND discount_amount >= 0 AND taxable_amount >= 0 AND tax_amount >= 0 AND final_line_amount >= 0");
                    table.CheckConstraint("ck_order_items_quantity", "quantity > 0");
                    table.ForeignKey(
                        name: "f_k_order_items_orders_tenant_id_shop_id_order_id",
                        columns: x => new { x.tenant_id, x.shop_id, x.order_id },
                        principalTable: "orders",
                        principalColumns: new[] { "tenant_id", "shop_id", "order_id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "f_k_order_items_product_skus_tenant_id_product_id_product_sku_id",
                        columns: x => new { x.tenant_id, x.product_id, x.product_sku_id },
                        principalTable: "product_skus",
                        principalColumns: new[] { "tenant_id", "product_id", "product_sku_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "order_notes",
                columns: table => new
                {
                    order_note_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_order_notes", x => x.order_note_id);
                    table.ForeignKey(
                        name: "f_k_order_notes_orders_tenant_id_shop_id_order_id",
                        columns: x => new { x.tenant_id, x.shop_id, x.order_id },
                        principalTable: "orders",
                        principalColumns: new[] { "tenant_id", "shop_id", "order_id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "order_status_history",
                columns: table => new
                {
                    order_status_history_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    previous_status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    new_status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    changed_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    remark = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_order_status_history", x => x.order_status_history_id);
                    table.ForeignKey(
                        name: "f_k_order_status_history_orders_tenant_id_shop_id_order_id",
                        columns: x => new { x.tenant_id, x.shop_id, x.order_id },
                        principalTable: "orders",
                        principalColumns: new[] { "tenant_id", "shop_id", "order_id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "order_price_adjustments",
                columns: table => new
                {
                    order_price_adjustment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    adjustment_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_order_price_adjustments", x => x.order_price_adjustment_id);
                    table.CheckConstraint("ck_order_price_adjustments_amount", "amount >= 0");
                    table.CheckConstraint("ck_order_price_adjustments_type", "adjustment_type IN ('manual_discount','price_override')");
                    table.ForeignKey(
                        name: "f_k_order_price_adjustments_order_items_tenant_id_shop_id_order~",
                        columns: x => new { x.tenant_id, x.shop_id, x.order_id, x.order_item_id },
                        principalTable: "order_items",
                        principalColumns: new[] { "tenant_id", "shop_id", "order_id", "order_item_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_order_price_adjustments_orders_tenant_id_shop_id_order_id",
                        columns: x => new { x.tenant_id, x.shop_id, x.order_id },
                        principalTable: "orders",
                        principalColumns: new[] { "tenant_id", "shop_id", "order_id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "role_permissions",
                columns: new[] { "role_permission_id", "permission_id", "role_id" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-000000001301"), new Guid("00000000-0000-0000-0000-000000000102"), new Guid("00000000-0000-0000-0000-000000000004") },
                    { new Guid("00000000-0000-0000-0000-000000001305"), new Guid("00000000-0000-0000-0000-000000000106"), new Guid("00000000-0000-0000-0000-000000000004") },
                    { new Guid("00000000-0000-0000-0000-000000001309"), new Guid("00000000-0000-0000-0000-000000000110"), new Guid("00000000-0000-0000-0000-000000000004") }
                });

            migrationBuilder.CreateIndex(
                name: "i_x_order_items_tenant_id_product_id_product_sku_id",
                table: "order_items",
                columns: new[] { "tenant_id", "product_id", "product_sku_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_order_items_tenant_id_product_sku_id",
                table: "order_items",
                columns: new[] { "tenant_id", "product_sku_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_order_items_tenant_id_shop_id_order_id",
                table: "order_items",
                columns: new[] { "tenant_id", "shop_id", "order_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_order_notes_tenant_id_shop_id_order_id_created_at",
                table: "order_notes",
                columns: new[] { "tenant_id", "shop_id", "order_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "i_x_order_price_adjustments_tenant_id_shop_id_order_id",
                table: "order_price_adjustments",
                columns: new[] { "tenant_id", "shop_id", "order_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_order_price_adjustments_tenant_id_shop_id_order_id_order_it~",
                table: "order_price_adjustments",
                columns: new[] { "tenant_id", "shop_id", "order_id", "order_item_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_order_status_history_tenant_id_shop_id_order_id_changed_at",
                table: "order_status_history",
                columns: new[] { "tenant_id", "shop_id", "order_id", "changed_at" });

            migrationBuilder.CreateIndex(
                name: "i_x_orders_tenant_id_customer_id_shop_id",
                table: "orders",
                columns: new[] { "tenant_id", "customer_id", "shop_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_orders_tenant_id_shop_id_customer_id_created_at",
                table: "orders",
                columns: new[] { "tenant_id", "shop_id", "customer_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "i_x_orders_tenant_id_shop_id_order_number",
                table: "orders",
                columns: new[] { "tenant_id", "shop_id", "order_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "i_x_orders_tenant_id_shop_id_status_created_at",
                table: "orders",
                columns: new[] { "tenant_id", "shop_id", "status", "created_at" });

            migrationBuilder.Sql("""
                ALTER TABLE order_number_sequences ENABLE ROW LEVEL SECURITY;
                ALTER TABLE order_number_sequences FORCE ROW LEVEL SECURITY;
                CREATE POLICY order_number_sequences_isolation ON order_number_sequences
                    USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE orders ENABLE ROW LEVEL SECURITY;
                ALTER TABLE orders FORCE ROW LEVEL SECURITY;
                CREATE POLICY orders_isolation ON orders
                    USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE order_items ENABLE ROW LEVEL SECURITY;
                ALTER TABLE order_items FORCE ROW LEVEL SECURITY;
                CREATE POLICY order_items_isolation ON order_items
                    USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE order_status_history ENABLE ROW LEVEL SECURITY;
                ALTER TABLE order_status_history FORCE ROW LEVEL SECURITY;
                CREATE POLICY order_status_history_isolation ON order_status_history
                    USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE order_notes ENABLE ROW LEVEL SECURITY;
                ALTER TABLE order_notes FORCE ROW LEVEL SECURITY;
                CREATE POLICY order_notes_isolation ON order_notes
                    USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE order_price_adjustments ENABLE ROW LEVEL SECURITY;
                ALTER TABLE order_price_adjustments FORCE ROW LEVEL SECURITY;
                CREATE POLICY order_price_adjustments_isolation ON order_price_adjustments
                    USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "order_notes");

            migrationBuilder.DropTable(
                name: "order_number_sequences");

            migrationBuilder.DropTable(
                name: "order_price_adjustments");

            migrationBuilder.DropTable(
                name: "order_status_history");

            migrationBuilder.DropTable(
                name: "order_items");

            migrationBuilder.DropTable(
                name: "orders");

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001301"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001305"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001309"));

            migrationBuilder.DropColumn(
                name: "order_number_prefix",
                table: "shop_settings");
        }
    }
}
