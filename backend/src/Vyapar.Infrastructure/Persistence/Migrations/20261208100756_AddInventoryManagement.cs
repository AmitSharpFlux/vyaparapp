using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional
#pragma warning disable CA1861 // Constant arrays in generated migration code

namespace Vyapar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddInventoryManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_document_number_sequences_type",
                table: "document_number_sequences");

            migrationBuilder.AddColumn<Guid>(
                name: "default_warehouse_id",
                table: "shop_settings",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "low_stock_alerts_enabled",
                table: "shop_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "require_adjustment_approval",
                table: "shop_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "reserve_stock_on_confirmation",
                table: "shop_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "stock_valuation_method",
                table: "shop_settings",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "weighted_average");

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                columns: table => new
                {
                    outbox_message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: true),
                    event_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_outbox_messages", x => x.outbox_message_id);
                    table.ForeignKey(
                        name: "f_k_outbox_messages_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "tenant_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "warehouses",
                columns: table => new
                {
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    warehouse_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    address_line1 = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    address_line2 = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    city = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    state = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    postal_code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    contact_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    contact_phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    contact_email = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_warehouses", x => x.warehouse_id);
                    table.UniqueConstraint("a_k_warehouses_tenant_id_shop_id_warehouse_id", x => new { x.tenant_id, x.shop_id, x.warehouse_id });
                    table.CheckConstraint("ck_warehouses_code", "warehouse_code ~ '^[A-Z0-9_-]{1,20}$'");
                    table.CheckConstraint("ck_warehouses_name", "length(btrim(warehouse_name)) > 0");
                    table.ForeignKey(
                        name: "f_k_warehouses_shops_tenant_id_shop_id",
                        columns: x => new { x.tenant_id, x.shop_id },
                        principalTable: "shops",
                        principalColumns: new[] { "tenant_id", "shop_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "inventory_adjustments",
                columns: table => new
                {
                    inventory_adjustment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    adjustment_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_sku_id = table.Column<Guid>(type: "uuid", nullable: false),
                    adjustment_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    stock_bucket = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    counted_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    system_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    applied_quantity_change = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    unit_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    remarks = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    requires_approval = table.Column<bool>(type: "boolean", nullable: false),
                    requested_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    decided_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_remarks = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_inventory_adjustments", x => x.inventory_adjustment_id);
                    table.CheckConstraint("ck_inventory_adjustments_applied", "(status = 'applied') = (applied_quantity_change IS NOT NULL)");
                    table.CheckConstraint("ck_inventory_adjustments_bucket", "stock_bucket IN ('on_hand','damaged','defective')");
                    table.CheckConstraint("ck_inventory_adjustments_cost", "unit_cost IS NULL OR unit_cost >= 0");
                    table.CheckConstraint("ck_inventory_adjustments_decision", "status = 'pending_approval' OR (decided_by_user_id IS NOT NULL AND decided_at IS NOT NULL)");
                    table.CheckConstraint("ck_inventory_adjustments_quantity", "(adjustment_type = 'physical_count' AND counted_quantity IS NOT NULL AND counted_quantity >= 0 AND quantity IS NULL) OR (adjustment_type <> 'physical_count' AND quantity IS NOT NULL AND quantity > 0 AND counted_quantity IS NULL)");
                    table.CheckConstraint("ck_inventory_adjustments_status", "status IN ('pending_approval','applied','rejected','cancelled')");
                    table.CheckConstraint("ck_inventory_adjustments_type", "adjustment_type IN ('physical_count','increase','decrease','mark_damaged','mark_defective','supplier_return')");
                    table.ForeignKey(
                        name: "f_k_inventory_adjustments_product_skus_tenant_id_product_sku_id",
                        columns: x => new { x.tenant_id, x.product_sku_id },
                        principalTable: "product_skus",
                        principalColumns: new[] { "tenant_id", "product_sku_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_inventory_adjustments_shops_tenant_id_shop_id",
                        columns: x => new { x.tenant_id, x.shop_id },
                        principalTable: "shops",
                        principalColumns: new[] { "tenant_id", "shop_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_inventory_adjustments_warehouses_tenant_id_shop_id_warehous~",
                        columns: x => new { x.tenant_id, x.shop_id, x.warehouse_id },
                        principalTable: "warehouses",
                        principalColumns: new[] { "tenant_id", "shop_id", "warehouse_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "inventory_stock",
                columns: table => new
                {
                    inventory_stock_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_sku_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    on_hand_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    reserved_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    damaged_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    defective_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    minimum_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_inventory_stock", x => x.inventory_stock_id);
                    table.UniqueConstraint("a_k_inventory_stock_tenant_id_shop_id_inventory_stock_id", x => new { x.tenant_id, x.shop_id, x.inventory_stock_id });
                    table.CheckConstraint("ck_inventory_stock_damaged", "damaged_quantity >= 0");
                    table.CheckConstraint("ck_inventory_stock_defective", "defective_quantity >= 0");
                    table.CheckConstraint("ck_inventory_stock_minimum", "minimum_quantity IS NULL OR minimum_quantity >= 0");
                    table.CheckConstraint("ck_inventory_stock_reserved", "reserved_quantity >= 0");
                    table.ForeignKey(
                        name: "f_k_inventory_stock_product_skus_tenant_id_product_sku_id",
                        columns: x => new { x.tenant_id, x.product_sku_id },
                        principalTable: "product_skus",
                        principalColumns: new[] { "tenant_id", "product_sku_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_inventory_stock_shops_tenant_id_shop_id",
                        columns: x => new { x.tenant_id, x.shop_id },
                        principalTable: "shops",
                        principalColumns: new[] { "tenant_id", "shop_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_inventory_stock_warehouses_tenant_id_shop_id_warehouse_id",
                        columns: x => new { x.tenant_id, x.shop_id, x.warehouse_id },
                        principalTable: "warehouses",
                        principalColumns: new[] { "tenant_id", "shop_id", "warehouse_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "warehouse_transfers",
                columns: table => new
                {
                    warehouse_transfer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    transfer_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    source_warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    destination_warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    transfer_date = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancelled_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cancelled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancellation_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_warehouse_transfers", x => x.warehouse_transfer_id);
                    table.UniqueConstraint("a_k_warehouse_transfers_tenant_id_shop_id_warehouse_transfer_id", x => new { x.tenant_id, x.shop_id, x.warehouse_transfer_id });
                    table.CheckConstraint("ck_warehouse_transfers_cancelled", "(status = 'cancelled') = (cancelled_at IS NOT NULL AND cancelled_by_user_id IS NOT NULL AND cancellation_reason IS NOT NULL)");
                    table.CheckConstraint("ck_warehouse_transfers_completed", "(status = 'completed') = (completed_at IS NOT NULL AND completed_by_user_id IS NOT NULL)");
                    table.CheckConstraint("ck_warehouse_transfers_distinct", "source_warehouse_id <> destination_warehouse_id");
                    table.CheckConstraint("ck_warehouse_transfers_status", "status IN ('pending','completed','cancelled')");
                    table.ForeignKey(
                        name: "f_k_warehouse_transfers_shops_tenant_id_shop_id",
                        columns: x => new { x.tenant_id, x.shop_id },
                        principalTable: "shops",
                        principalColumns: new[] { "tenant_id", "shop_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_warehouse_transfers_warehouses_tenant_id_shop_id_destinatio~",
                        columns: x => new { x.tenant_id, x.shop_id, x.destination_warehouse_id },
                        principalTable: "warehouses",
                        principalColumns: new[] { "tenant_id", "shop_id", "warehouse_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_warehouse_transfers_warehouses_tenant_id_shop_id_source_war~",
                        columns: x => new { x.tenant_id, x.shop_id, x.source_warehouse_id },
                        principalTable: "warehouses",
                        principalColumns: new[] { "tenant_id", "shop_id", "warehouse_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "inventory_transactions",
                columns: table => new
                {
                    inventory_transaction_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence_number = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    inventory_stock_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_sku_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    transaction_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    stock_bucket = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    previous_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    updated_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    movement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    reference_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reference_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    order_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    order_fulfillment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sales_return_id = table.Column<Guid>(type: "uuid", nullable: true),
                    warehouse_transfer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    inventory_adjustment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    transaction_date = table.Column<DateOnly>(type: "date", nullable: false),
                    remarks = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_inventory_transactions", x => x.inventory_transaction_id);
                    table.CheckConstraint("ck_inventory_transactions_bucket", "stock_bucket IN ('on_hand','reserved','damaged','defective')");
                    table.CheckConstraint("ck_inventory_transactions_cost", "unit_cost IS NULL OR unit_cost >= 0");
                    table.CheckConstraint("ck_inventory_transactions_quantity", "quantity <> 0 AND updated_quantity = previous_quantity + quantity");
                    table.CheckConstraint("ck_inventory_transactions_reservation_bucket", "(transaction_type IN ('reservation','reservation_release')) = (stock_bucket = 'reserved')");
                    table.CheckConstraint("ck_inventory_transactions_type", "transaction_type IN ('opening_stock','stock_in','sales_out','customer_return','supplier_return','stock_adjustment','warehouse_transfer','damage','correction','reservation','reservation_release')");
                    table.ForeignKey(
                        name: "f_k_inventory_transactions_inventory_adjustments_inventory_adju~",
                        column: x => x.inventory_adjustment_id,
                        principalTable: "inventory_adjustments",
                        principalColumn: "inventory_adjustment_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_inventory_transactions_inventory_stock_tenant_id_shop_id_in~",
                        columns: x => new { x.tenant_id, x.shop_id, x.inventory_stock_id },
                        principalTable: "inventory_stock",
                        principalColumns: new[] { "tenant_id", "shop_id", "inventory_stock_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_inventory_transactions_order_fulfillments_order_fulfillment~",
                        column: x => x.order_fulfillment_id,
                        principalTable: "order_fulfillments",
                        principalColumn: "order_fulfillment_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_inventory_transactions_order_items_order_item_id",
                        column: x => x.order_item_id,
                        principalTable: "order_items",
                        principalColumn: "order_item_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_inventory_transactions_orders_order_id",
                        column: x => x.order_id,
                        principalTable: "orders",
                        principalColumn: "order_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_inventory_transactions_product_skus_tenant_id_product_sku_id",
                        columns: x => new { x.tenant_id, x.product_sku_id },
                        principalTable: "product_skus",
                        principalColumns: new[] { "tenant_id", "product_sku_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_inventory_transactions_sales_returns_sales_return_id",
                        column: x => x.sales_return_id,
                        principalTable: "sales_returns",
                        principalColumn: "sales_return_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_inventory_transactions_shops_tenant_id_shop_id",
                        columns: x => new { x.tenant_id, x.shop_id },
                        principalTable: "shops",
                        principalColumns: new[] { "tenant_id", "shop_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_inventory_transactions_warehouse_transfers_warehouse_transf~",
                        column: x => x.warehouse_transfer_id,
                        principalTable: "warehouse_transfers",
                        principalColumn: "warehouse_transfer_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_inventory_transactions_warehouses_tenant_id_shop_id_warehou~",
                        columns: x => new { x.tenant_id, x.shop_id, x.warehouse_id },
                        principalTable: "warehouses",
                        principalColumns: new[] { "tenant_id", "shop_id", "warehouse_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "warehouse_transfer_items",
                columns: table => new
                {
                    warehouse_transfer_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_transfer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_sku_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_warehouse_transfer_items", x => x.warehouse_transfer_item_id);
                    table.CheckConstraint("ck_warehouse_transfer_items_quantity", "quantity > 0");
                    table.ForeignKey(
                        name: "f_k_warehouse_transfer_items_product_skus_tenant_id_product_sku~",
                        columns: x => new { x.tenant_id, x.product_sku_id },
                        principalTable: "product_skus",
                        principalColumns: new[] { "tenant_id", "product_sku_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_warehouse_transfer_items_shops_tenant_id_shop_id",
                        columns: x => new { x.tenant_id, x.shop_id },
                        principalTable: "shops",
                        principalColumns: new[] { "tenant_id", "shop_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_warehouse_transfer_items_warehouse_transfers_tenant_id_shop~",
                        columns: x => new { x.tenant_id, x.shop_id, x.warehouse_transfer_id },
                        principalTable: "warehouse_transfers",
                        principalColumns: new[] { "tenant_id", "shop_id", "warehouse_transfer_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "permissions",
                columns: new[] { "permission_id", "created_at", "permission_code", "permission_name" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-000000000162"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "inventory.view", "inventory view" },
                    { new Guid("00000000-0000-0000-0000-000000000163"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "inventory.stock_in", "inventory stock_in" },
                    { new Guid("00000000-0000-0000-0000-000000000164"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "inventory.adjust", "inventory adjust" },
                    { new Guid("00000000-0000-0000-0000-000000000165"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "inventory.adjustments.approve", "inventory adjustments approve" },
                    { new Guid("00000000-0000-0000-0000-000000000166"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "inventory.transfer", "inventory transfer" },
                    { new Guid("00000000-0000-0000-0000-000000000167"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "inventory.valuation.view", "inventory valuation view" }
                });

            migrationBuilder.InsertData(
                table: "role_permissions",
                columns: new[] { "role_permission_id", "permission_id", "role_id" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-000000001061"), new Guid("00000000-0000-0000-0000-000000000162"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001062"), new Guid("00000000-0000-0000-0000-000000000163"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001063"), new Guid("00000000-0000-0000-0000-000000000164"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001064"), new Guid("00000000-0000-0000-0000-000000000165"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001065"), new Guid("00000000-0000-0000-0000-000000000166"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001066"), new Guid("00000000-0000-0000-0000-000000000167"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001161"), new Guid("00000000-0000-0000-0000-000000000162"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001162"), new Guid("00000000-0000-0000-0000-000000000163"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001163"), new Guid("00000000-0000-0000-0000-000000000164"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001164"), new Guid("00000000-0000-0000-0000-000000000165"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001165"), new Guid("00000000-0000-0000-0000-000000000166"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001166"), new Guid("00000000-0000-0000-0000-000000000167"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001261"), new Guid("00000000-0000-0000-0000-000000000162"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001262"), new Guid("00000000-0000-0000-0000-000000000163"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001263"), new Guid("00000000-0000-0000-0000-000000000164"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001264"), new Guid("00000000-0000-0000-0000-000000000165"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001265"), new Guid("00000000-0000-0000-0000-000000000166"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001266"), new Guid("00000000-0000-0000-0000-000000000167"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001361"), new Guid("00000000-0000-0000-0000-000000000162"), new Guid("00000000-0000-0000-0000-000000000004") },
                    { new Guid("00000000-0000-0000-0000-000000001461"), new Guid("00000000-0000-0000-0000-000000000162"), new Guid("00000000-0000-0000-0000-000000000005") },
                    { new Guid("00000000-0000-0000-0000-000000001561"), new Guid("00000000-0000-0000-0000-000000000162"), new Guid("00000000-0000-0000-0000-000000000006") },
                    { new Guid("00000000-0000-0000-0000-000000001562"), new Guid("00000000-0000-0000-0000-000000000163"), new Guid("00000000-0000-0000-0000-000000000006") },
                    { new Guid("00000000-0000-0000-0000-000000001563"), new Guid("00000000-0000-0000-0000-000000000164"), new Guid("00000000-0000-0000-0000-000000000006") },
                    { new Guid("00000000-0000-0000-0000-000000001565"), new Guid("00000000-0000-0000-0000-000000000166"), new Guid("00000000-0000-0000-0000-000000000006") },
                    { new Guid("00000000-0000-0000-0000-000000001566"), new Guid("00000000-0000-0000-0000-000000000167"), new Guid("00000000-0000-0000-0000-000000000006") }
                });

            migrationBuilder.CreateIndex(
                name: "i_x_shop_settings_tenant_id_shop_id_default_warehouse_id",
                table: "shop_settings",
                columns: new[] { "tenant_id", "shop_id", "default_warehouse_id" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_shop_settings_stock_valuation_method",
                table: "shop_settings",
                sql: "stock_valuation_method IN ('fifo','weighted_average')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_document_number_sequences_type",
                table: "document_number_sequences",
                sql: "document_type IN ('invoice','payment','sales_return','credit_note','refund','inventory_adjustment','warehouse_transfer')");

            migrationBuilder.CreateIndex(
                name: "i_x_inventory_adjustments_tenant_id_product_sku_id",
                table: "inventory_adjustments",
                columns: new[] { "tenant_id", "product_sku_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_inventory_adjustments_tenant_id_shop_id_status",
                table: "inventory_adjustments",
                columns: new[] { "tenant_id", "shop_id", "status" });

            migrationBuilder.CreateIndex(
                name: "i_x_inventory_adjustments_tenant_id_shop_id_warehouse_id",
                table: "inventory_adjustments",
                columns: new[] { "tenant_id", "shop_id", "warehouse_id" });

            migrationBuilder.CreateIndex(
                name: "ux_inventory_adjustments_shop_number",
                table: "inventory_adjustments",
                columns: new[] { "tenant_id", "shop_id", "adjustment_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "i_x_inventory_stock_tenant_id_product_sku_id",
                table: "inventory_stock",
                columns: new[] { "tenant_id", "product_sku_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_inventory_stock_tenant_id_shop_id_warehouse_id",
                table: "inventory_stock",
                columns: new[] { "tenant_id", "shop_id", "warehouse_id" });

            migrationBuilder.CreateIndex(
                name: "ux_inventory_stock_sku_warehouse",
                table: "inventory_stock",
                columns: new[] { "tenant_id", "shop_id", "product_sku_id", "warehouse_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "i_x_inventory_transactions_inventory_adjustment_id",
                table: "inventory_transactions",
                column: "inventory_adjustment_id");

            migrationBuilder.CreateIndex(
                name: "i_x_inventory_transactions_order_fulfillment_id",
                table: "inventory_transactions",
                column: "order_fulfillment_id",
                filter: "order_fulfillment_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "i_x_inventory_transactions_order_id",
                table: "inventory_transactions",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "i_x_inventory_transactions_order_item_id",
                table: "inventory_transactions",
                column: "order_item_id",
                filter: "order_item_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "i_x_inventory_transactions_reference_type_reference_id",
                table: "inventory_transactions",
                columns: new[] { "reference_type", "reference_id" },
                filter: "reference_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "i_x_inventory_transactions_sales_return_id",
                table: "inventory_transactions",
                column: "sales_return_id");

            migrationBuilder.CreateIndex(
                name: "i_x_inventory_transactions_tenant_id_product_sku_id",
                table: "inventory_transactions",
                columns: new[] { "tenant_id", "product_sku_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_inventory_transactions_tenant_id_shop_id_inventory_stock_id~",
                table: "inventory_transactions",
                columns: new[] { "tenant_id", "shop_id", "inventory_stock_id", "stock_bucket" });

            migrationBuilder.CreateIndex(
                name: "i_x_inventory_transactions_tenant_id_shop_id_product_sku_id_seq~",
                table: "inventory_transactions",
                columns: new[] { "tenant_id", "shop_id", "product_sku_id", "sequence_number" });

            migrationBuilder.CreateIndex(
                name: "i_x_inventory_transactions_tenant_id_shop_id_transaction_date",
                table: "inventory_transactions",
                columns: new[] { "tenant_id", "shop_id", "transaction_date" });

            migrationBuilder.CreateIndex(
                name: "i_x_inventory_transactions_tenant_id_shop_id_warehouse_id",
                table: "inventory_transactions",
                columns: new[] { "tenant_id", "shop_id", "warehouse_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_inventory_transactions_warehouse_transfer_id",
                table: "inventory_transactions",
                column: "warehouse_transfer_id");

            migrationBuilder.CreateIndex(
                name: "i_x_outbox_messages_tenant_id",
                table: "outbox_messages",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_pending",
                table: "outbox_messages",
                column: "occurred_at",
                filter: "processed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "i_x_warehouse_transfer_items_tenant_id_product_sku_id",
                table: "warehouse_transfer_items",
                columns: new[] { "tenant_id", "product_sku_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_warehouse_transfer_items_tenant_id_shop_id_warehouse_transf~",
                table: "warehouse_transfer_items",
                columns: new[] { "tenant_id", "shop_id", "warehouse_transfer_id" });

            migrationBuilder.CreateIndex(
                name: "ux_warehouse_transfer_items_sku_once",
                table: "warehouse_transfer_items",
                columns: new[] { "warehouse_transfer_id", "product_sku_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "i_x_warehouse_transfers_tenant_id_shop_id_destination_warehouse~",
                table: "warehouse_transfers",
                columns: new[] { "tenant_id", "shop_id", "destination_warehouse_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_warehouse_transfers_tenant_id_shop_id_source_warehouse_id",
                table: "warehouse_transfers",
                columns: new[] { "tenant_id", "shop_id", "source_warehouse_id" });

            migrationBuilder.CreateIndex(
                name: "ux_warehouse_transfers_shop_number",
                table: "warehouse_transfers",
                columns: new[] { "tenant_id", "shop_id", "transfer_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_warehouses_shop_code",
                table: "warehouses",
                columns: new[] { "tenant_id", "shop_id", "warehouse_code" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "f_k_shop_settings_warehouses_tenant_id_shop_id_default_warehous~",
                table: "shop_settings",
                columns: new[] { "tenant_id", "shop_id", "default_warehouse_id" },
                principalTable: "warehouses",
                principalColumns: new[] { "tenant_id", "shop_id", "warehouse_id" },
                onDelete: ReferentialAction.Restrict);
            // Shops that already had inventory switched on get a MAIN warehouse as their default.
            migrationBuilder.Sql("""
                INSERT INTO warehouses (warehouse_id, tenant_id, shop_id, warehouse_code, warehouse_name, is_active, created_by_user_id, created_at, updated_at)
                SELECT gen_random_uuid(), s.tenant_id, s.shop_id, 'MAIN', 'Main warehouse', TRUE, '00000000-0000-0000-0000-000000000000', now(), now()
                FROM shop_settings s
                WHERE s.inventory_enabled AND s.default_warehouse_id IS NULL;
                UPDATE shop_settings s SET default_warehouse_id = w.warehouse_id
                FROM warehouses w
                WHERE w.tenant_id = s.tenant_id AND w.shop_id = s.shop_id AND w.warehouse_code = 'MAIN'
                  AND s.inventory_enabled AND s.default_warehouse_id IS NULL;
                """);

            migrationBuilder.Sql("""
                -- History is append-only; stock rows, warehouses and inventory documents are never deleted.
                CREATE TRIGGER trg_inventory_transactions_append_only BEFORE UPDATE OR DELETE ON inventory_transactions
                    FOR EACH ROW EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_warehouse_transfer_items_append_only BEFORE UPDATE OR DELETE ON warehouse_transfer_items
                    FOR EACH ROW EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_inventory_stock_no_delete BEFORE DELETE ON inventory_stock
                    FOR EACH ROW EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_warehouses_no_delete BEFORE DELETE ON warehouses
                    FOR EACH ROW EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_inventory_adjustments_no_delete BEFORE DELETE ON inventory_adjustments
                    FOR EACH ROW EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_warehouse_transfers_no_delete BEFORE DELETE ON warehouse_transfers
                    FOR EACH ROW EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_inventory_transactions_no_truncate BEFORE TRUNCATE ON inventory_transactions
                    FOR EACH STATEMENT EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_inventory_stock_no_truncate BEFORE TRUNCATE ON inventory_stock
                    FOR EACH STATEMENT EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_inventory_adjustments_no_truncate BEFORE TRUNCATE ON inventory_adjustments
                    FOR EACH STATEMENT EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_warehouse_transfers_no_truncate BEFORE TRUNCATE ON warehouse_transfers
                    FOR EACH STATEMENT EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_warehouse_transfer_items_no_truncate BEFORE TRUNCATE ON warehouse_transfer_items
                    FOR EACH STATEMENT EXECUTE FUNCTION billing_reject_change();

                -- A stock row keeps its identity, and cannot be oversold unless the shop allows negative stock.
                CREATE FUNCTION inventory_stock_guard() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE
                    allow_negative boolean;
                BEGIN
                    IF NEW.tenant_id <> OLD.tenant_id OR NEW.shop_id <> OLD.shop_id
                        OR NEW.product_sku_id <> OLD.product_sku_id OR NEW.warehouse_id <> OLD.warehouse_id THEN
                        RAISE EXCEPTION 'inventory_immutable: stock row % cannot move to another SKU or warehouse', OLD.inventory_stock_id;
                    END IF;
                    IF (NEW.on_hand_quantity < 0 AND NEW.on_hand_quantity < OLD.on_hand_quantity)
                        OR (NEW.on_hand_quantity - NEW.reserved_quantity < 0
                            AND NEW.on_hand_quantity - NEW.reserved_quantity < OLD.on_hand_quantity - OLD.reserved_quantity) THEN
                        SELECT allow_negative_stock INTO allow_negative FROM shop_settings
                        WHERE tenant_id = NEW.tenant_id AND shop_id = NEW.shop_id;
                        IF NOT coalesce(allow_negative, FALSE) THEN
                            RAISE EXCEPTION 'insufficient_stock: stock row % would be oversold', NEW.inventory_stock_id;
                        END IF;
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER trg_inventory_stock_guard BEFORE UPDATE ON inventory_stock
                    FOR EACH ROW EXECUTE FUNCTION inventory_stock_guard();

                -- Checked at commit: every stock bucket equals the sum of its transactions, so stock can never change
                -- without a transaction record (nor a transaction be recorded without changing stock).
                CREATE FUNCTION inventory_stock_matches_ledger() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE
                    s inventory_stock%ROWTYPE;
                    on_hand numeric; reserved numeric; damaged numeric; defective numeric;
                BEGIN
                    SELECT * INTO s FROM inventory_stock WHERE inventory_stock_id = NEW.inventory_stock_id;
                    SELECT coalesce(sum(quantity) FILTER (WHERE stock_bucket = 'on_hand'), 0),
                           coalesce(sum(quantity) FILTER (WHERE stock_bucket = 'reserved'), 0),
                           coalesce(sum(quantity) FILTER (WHERE stock_bucket = 'damaged'), 0),
                           coalesce(sum(quantity) FILTER (WHERE stock_bucket = 'defective'), 0)
                    INTO on_hand, reserved, damaged, defective
                    FROM inventory_transactions WHERE inventory_stock_id = NEW.inventory_stock_id;
                    IF s.on_hand_quantity <> on_hand OR s.reserved_quantity <> reserved
                        OR s.damaged_quantity <> damaged OR s.defective_quantity <> defective THEN
                        RAISE EXCEPTION 'inventory_ledger_mismatch: stock row % does not match its transactions', NEW.inventory_stock_id;
                    END IF;
                    RETURN NULL;
                END $$;
                CREATE CONSTRAINT TRIGGER trg_inventory_stock_matches_ledger AFTER INSERT OR UPDATE ON inventory_stock
                    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION inventory_stock_matches_ledger();
                CREATE CONSTRAINT TRIGGER trg_inventory_transactions_match_stock AFTER INSERT ON inventory_transactions
                    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION inventory_stock_matches_ledger();

                -- Decided adjustments and finished transfers are history.
                CREATE FUNCTION inventory_documents_protect() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_TABLE_NAME = 'inventory_adjustments' AND OLD.status <> 'pending_approval'
                        OR TG_TABLE_NAME = 'warehouse_transfers' AND OLD.status <> 'pending' THEN
                        RAISE EXCEPTION 'inventory_immutable: % is already %', TG_TABLE_NAME, OLD.status;
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER trg_inventory_adjustments_protect BEFORE UPDATE ON inventory_adjustments
                    FOR EACH ROW EXECUTE FUNCTION inventory_documents_protect();
                CREATE TRIGGER trg_warehouse_transfers_protect BEFORE UPDATE ON warehouse_transfers
                    FOR EACH ROW EXECUTE FUNCTION inventory_documents_protect();
                """);

            migrationBuilder.Sql("""
                ALTER TABLE warehouses ENABLE ROW LEVEL SECURITY;
                ALTER TABLE warehouses FORCE ROW LEVEL SECURITY;
                CREATE POLICY warehouses_isolation ON warehouses
                    USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE inventory_stock ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory_stock FORCE ROW LEVEL SECURITY;
                CREATE POLICY inventory_stock_isolation ON inventory_stock
                    USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE inventory_adjustments ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory_adjustments FORCE ROW LEVEL SECURITY;
                CREATE POLICY inventory_adjustments_isolation ON inventory_adjustments
                    USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE warehouse_transfers ENABLE ROW LEVEL SECURITY;
                ALTER TABLE warehouse_transfers FORCE ROW LEVEL SECURITY;
                CREATE POLICY warehouse_transfers_isolation ON warehouse_transfers
                    USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE inventory_transactions ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory_transactions FORCE ROW LEVEL SECURITY;
                CREATE POLICY inventory_transactions_read ON inventory_transactions FOR SELECT USING (tenant_id = current_tenant_id());
                CREATE POLICY inventory_transactions_append ON inventory_transactions FOR INSERT WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE warehouse_transfer_items ENABLE ROW LEVEL SECURITY;
                ALTER TABLE warehouse_transfer_items FORCE ROW LEVEL SECURITY;
                CREATE POLICY warehouse_transfer_items_read ON warehouse_transfer_items FOR SELECT USING (tenant_id = current_tenant_id());
                CREATE POLICY warehouse_transfer_items_append ON warehouse_transfer_items FOR INSERT WITH CHECK (tenant_id = current_tenant_id());

                -- The outbox is written by tenants under RLS and drained by the worker through the SECURITY DEFINER
                -- functions below. RLS is enabled but not forced, so these functions (owned by the table owner) see
                -- every tenant's messages while the application role only sees and writes its own.
                ALTER TABLE outbox_messages ENABLE ROW LEVEL SECURITY;
                CREATE POLICY outbox_messages_isolation ON outbox_messages
                    USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());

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
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION IF EXISTS outbox_fail(uuid, text);
                DROP FUNCTION IF EXISTS outbox_complete(uuid);
                DROP FUNCTION IF EXISTS outbox_claim(integer);
                DROP FUNCTION IF EXISTS inventory_documents_protect() CASCADE;
                DROP FUNCTION IF EXISTS inventory_stock_matches_ledger() CASCADE;
                DROP FUNCTION IF EXISTS inventory_stock_guard() CASCADE;
                DROP TRIGGER IF EXISTS trg_inventory_transactions_no_truncate ON inventory_transactions;
                DROP TRIGGER IF EXISTS trg_inventory_stock_no_truncate ON inventory_stock;
                DROP TRIGGER IF EXISTS trg_inventory_adjustments_no_truncate ON inventory_adjustments;
                DROP TRIGGER IF EXISTS trg_warehouse_transfers_no_truncate ON warehouse_transfers;
                DROP TRIGGER IF EXISTS trg_warehouse_transfer_items_no_truncate ON warehouse_transfer_items;
                UPDATE shop_settings SET default_warehouse_id = NULL;
                """);

            migrationBuilder.DropForeignKey(
                name: "f_k_shop_settings_warehouses_tenant_id_shop_id_default_warehous~",
                table: "shop_settings");

            migrationBuilder.DropTable(
                name: "inventory_transactions");

            migrationBuilder.DropTable(
                name: "outbox_messages");

            migrationBuilder.DropTable(
                name: "warehouse_transfer_items");

            migrationBuilder.DropTable(
                name: "inventory_adjustments");

            migrationBuilder.DropTable(
                name: "inventory_stock");

            migrationBuilder.DropTable(
                name: "warehouse_transfers");

            migrationBuilder.DropTable(
                name: "warehouses");

            migrationBuilder.DropIndex(
                name: "i_x_shop_settings_tenant_id_shop_id_default_warehouse_id",
                table: "shop_settings");

            migrationBuilder.DropCheckConstraint(
                name: "ck_shop_settings_stock_valuation_method",
                table: "shop_settings");

            migrationBuilder.DropCheckConstraint(
                name: "ck_document_number_sequences_type",
                table: "document_number_sequences");

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001061"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001062"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001063"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001064"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001065"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001066"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001161"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001162"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001163"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001164"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001165"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001166"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001261"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001262"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001263"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001264"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001265"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001266"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001361"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001461"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001561"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001562"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001563"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001565"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001566"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000162"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000163"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000164"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000165"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000166"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000167"));

            migrationBuilder.DropColumn(
                name: "default_warehouse_id",
                table: "shop_settings");

            migrationBuilder.DropColumn(
                name: "low_stock_alerts_enabled",
                table: "shop_settings");

            migrationBuilder.DropColumn(
                name: "require_adjustment_approval",
                table: "shop_settings");

            migrationBuilder.DropColumn(
                name: "reserve_stock_on_confirmation",
                table: "shop_settings");

            migrationBuilder.DropColumn(
                name: "stock_valuation_method",
                table: "shop_settings");

            migrationBuilder.AddCheckConstraint(
                name: "ck_document_number_sequences_type",
                table: "document_number_sequences",
                sql: "document_type IN ('invoice','payment','sales_return','credit_note','refund')");
        }
    }
}
