using System;
using Microsoft.EntityFrameworkCore.Migrations;

#pragma warning disable CA1861

#nullable disable

namespace Vyapar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBulkOrderFulfillment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "expected_fulfillment_date",
                table: "orders",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_bulk_order",
                table: "orders",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "remaining_close_reason",
                table: "orders",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "remaining_closed_at",
                table: "orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "remaining_closed_by_user_id",
                table: "orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "bulk_order_amendments",
                columns: table => new
                {
                    bulk_order_amendment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    requested_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reviewed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reviewed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    review_remark = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_bulk_order_amendments", x => x.bulk_order_amendment_id);
                    table.UniqueConstraint("a_k_bulk_order_amendments_tenant_id_shop_id_order_id_bulk_order~", x => new { x.tenant_id, x.shop_id, x.order_id, x.bulk_order_amendment_id });
                    table.CheckConstraint("ck_bulk_order_amendments_status", "status IN ('requested','approved','rejected')");
                    table.ForeignKey(
                        name: "f_k_bulk_order_amendments_orders_tenant_id_shop_id_order_id",
                        columns: x => new { x.tenant_id, x.shop_id, x.order_id },
                        principalTable: "orders",
                        principalColumns: new[] { "tenant_id", "shop_id", "order_id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "order_fulfillments",
                columns: table => new
                {
                    order_fulfillment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fulfillment_number = table.Column<int>(type: "integer", nullable: false),
                    scheduled_date = table.Column<DateOnly>(type: "date", nullable: true),
                    fulfilled_date = table.Column<DateOnly>(type: "date", nullable: true),
                    fulfillment_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    handled_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cancelled_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    cancellation_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    cancelled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_order_fulfillments", x => x.order_fulfillment_id);
                    table.UniqueConstraint("a_k_order_fulfillments_tenant_id_shop_id_order_id_order_fulfill~", x => new { x.tenant_id, x.shop_id, x.order_id, x.order_fulfillment_id });
                    table.CheckConstraint("ck_order_fulfillments_number", "fulfillment_number > 0");
                    table.CheckConstraint("ck_order_fulfillments_status", "status IN ('pending','scheduled','in_progress','partially_completed','completed','cancelled')");
                    table.CheckConstraint("ck_order_fulfillments_type", "fulfillment_type IN ('collection','delivery')");
                    table.ForeignKey(
                        name: "f_k_order_fulfillments_orders_tenant_id_shop_id_order_id",
                        columns: x => new { x.tenant_id, x.shop_id, x.order_id },
                        principalTable: "orders",
                        principalColumns: new[] { "tenant_id", "shop_id", "order_id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "bulk_order_amendment_items",
                columns: table => new
                {
                    bulk_order_amendment_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bulk_order_amendment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    previous_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    requested_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    previous_unit_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    requested_unit_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    previous_snapshot_json = table.Column<string>(type: "jsonb", nullable: false),
                    approved_snapshot_json = table.Column<string>(type: "jsonb", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_bulk_order_amendment_items", x => x.bulk_order_amendment_item_id);
                    table.CheckConstraint("ck_bulk_order_amendment_items_change", "requested_quantity IS NOT NULL OR requested_unit_price IS NOT NULL");
                    table.CheckConstraint("ck_bulk_order_amendment_items_prices", "previous_unit_price >= 0 AND (requested_unit_price IS NULL OR requested_unit_price >= 0)");
                    table.CheckConstraint("ck_bulk_order_amendment_items_quantities", "previous_quantity > 0 AND (requested_quantity IS NULL OR requested_quantity > 0)");
                    table.ForeignKey(
                        name: "f_k_bulk_order_amendment_items_bulk_order_amendments_tenant_id_~",
                        columns: x => new { x.tenant_id, x.shop_id, x.order_id, x.bulk_order_amendment_id },
                        principalTable: "bulk_order_amendments",
                        principalColumns: new[] { "tenant_id", "shop_id", "order_id", "bulk_order_amendment_id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "f_k_bulk_order_amendment_items_order_items_tenant_id_shop_id_or~",
                        columns: x => new { x.tenant_id, x.shop_id, x.order_id, x.order_item_id },
                        principalTable: "order_items",
                        principalColumns: new[] { "tenant_id", "shop_id", "order_id", "order_item_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "order_fulfillment_items",
                columns: table => new
                {
                    order_fulfillment_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_fulfillment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    planned_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    fulfilled_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    price_snapshot_json = table.Column<string>(type: "jsonb", nullable: true),
                    tax_snapshot_json = table.Column<string>(type: "jsonb", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_order_fulfillment_items", x => x.order_fulfillment_item_id);
                    table.CheckConstraint("ck_order_fulfillment_items_quantities", "planned_quantity > 0 AND fulfilled_quantity >= 0 AND fulfilled_quantity <= planned_quantity");
                    table.CheckConstraint("ck_order_fulfillment_items_unit_price", "unit_price >= 0");
                    table.ForeignKey(
                        name: "f_k_order_fulfillment_items_order_fulfillments_tenant_id_shop_i~",
                        columns: x => new { x.tenant_id, x.shop_id, x.order_id, x.order_fulfillment_id },
                        principalTable: "order_fulfillments",
                        principalColumns: new[] { "tenant_id", "shop_id", "order_id", "order_fulfillment_id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "f_k_order_fulfillment_items_order_items_tenant_id_shop_id_order~",
                        columns: x => new { x.tenant_id, x.shop_id, x.order_id, x.order_item_id },
                        principalTable: "order_items",
                        principalColumns: new[] { "tenant_id", "shop_id", "order_id", "order_item_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "i_x_bulk_order_amendment_items_tenant_id_shop_id_order_id_bulk_~",
                table: "bulk_order_amendment_items",
                columns: new[] { "tenant_id", "shop_id", "order_id", "bulk_order_amendment_id", "order_item_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "i_x_bulk_order_amendment_items_tenant_id_shop_id_order_id_order~",
                table: "bulk_order_amendment_items",
                columns: new[] { "tenant_id", "shop_id", "order_id", "order_item_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_bulk_order_amendments_tenant_id_shop_id_order_id",
                table: "bulk_order_amendments",
                columns: new[] { "tenant_id", "shop_id", "order_id" },
                unique: true,
                filter: "status = 'requested'");

            migrationBuilder.CreateIndex(
                name: "i_x_bulk_order_amendments_tenant_id_shop_id_order_id_requested_~",
                table: "bulk_order_amendments",
                columns: new[] { "tenant_id", "shop_id", "order_id", "requested_at" });

            migrationBuilder.CreateIndex(
                name: "i_x_order_fulfillment_items_tenant_id_shop_id_order_id_order_fu~",
                table: "order_fulfillment_items",
                columns: new[] { "tenant_id", "shop_id", "order_id", "order_fulfillment_id", "order_item_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "i_x_order_fulfillment_items_tenant_id_shop_id_order_id_order_it~",
                table: "order_fulfillment_items",
                columns: new[] { "tenant_id", "shop_id", "order_id", "order_item_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_order_fulfillments_tenant_id_shop_id_order_id_fulfillment_n~",
                table: "order_fulfillments",
                columns: new[] { "tenant_id", "shop_id", "order_id", "fulfillment_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "i_x_order_fulfillments_tenant_id_shop_id_order_id_status_schedu~",
                table: "order_fulfillments",
                columns: new[] { "tenant_id", "shop_id", "order_id", "status", "scheduled_date" });

            migrationBuilder.Sql("""
                ALTER TABLE order_fulfillments ENABLE ROW LEVEL SECURITY;
                ALTER TABLE order_fulfillments FORCE ROW LEVEL SECURITY;
                CREATE POLICY order_fulfillments_isolation ON order_fulfillments
                    USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE order_fulfillment_items ENABLE ROW LEVEL SECURITY;
                ALTER TABLE order_fulfillment_items FORCE ROW LEVEL SECURITY;
                CREATE POLICY order_fulfillment_items_isolation ON order_fulfillment_items
                    USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE bulk_order_amendments ENABLE ROW LEVEL SECURITY;
                ALTER TABLE bulk_order_amendments FORCE ROW LEVEL SECURITY;
                CREATE POLICY bulk_order_amendments_isolation ON bulk_order_amendments
                    USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE bulk_order_amendment_items ENABLE ROW LEVEL SECURITY;
                ALTER TABLE bulk_order_amendment_items FORCE ROW LEVEL SECURITY;
                CREATE POLICY bulk_order_amendment_items_isolation ON bulk_order_amendment_items
                    USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "bulk_order_amendment_items");

            migrationBuilder.DropTable(
                name: "order_fulfillment_items");

            migrationBuilder.DropTable(
                name: "bulk_order_amendments");

            migrationBuilder.DropTable(
                name: "order_fulfillments");

            migrationBuilder.DropColumn(
                name: "expected_fulfillment_date",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "is_bulk_order",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "remaining_close_reason",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "remaining_closed_at",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "remaining_closed_by_user_id",
                table: "orders");
        }
    }
}
