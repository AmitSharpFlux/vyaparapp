using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional
#pragma warning disable CA1861 // Constant arrays in generated migration code

namespace Vyapar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReportingModule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "report_exports",
                columns: table => new
                {
                    report_export_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    report_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    report_title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    format = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    parameters_json = table.Column<string>(type: "jsonb", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    requested_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    row_count = table.Column<int>(type: "integer", nullable: true),
                    file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    storage_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    content_type = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    size_bytes = table.Column<long>(type: "bigint", nullable: true),
                    error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_report_exports", x => x.report_export_id);
                    table.CheckConstraint("ck_report_exports_format", "format IN ('csv','xlsx','pdf')");
                    table.CheckConstraint("ck_report_exports_status", "status IN ('queued','processing','completed','failed')");
                    table.ForeignKey(
                        name: "f_k_report_exports_shops_shop_id",
                        column: x => x.shop_id,
                        principalTable: "shops",
                        principalColumn: "shop_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_report_exports_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "tenant_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_report_exports_users_requested_by_user_id",
                        column: x => x.requested_by_user_id,
                        principalTable: "users",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "permissions",
                columns: new[] { "permission_id", "created_at", "permission_code", "permission_name" },
                values: new object[] { new Guid("00000000-0000-0000-0000-000000000168"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "reports.export", "reports export" });

            migrationBuilder.InsertData(
                table: "role_permissions",
                columns: new[] { "role_permission_id", "permission_id", "role_id" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-000000001067"), new Guid("00000000-0000-0000-0000-000000000168"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001167"), new Guid("00000000-0000-0000-0000-000000000168"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001267"), new Guid("00000000-0000-0000-0000-000000000168"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001567"), new Guid("00000000-0000-0000-0000-000000000168"), new Guid("00000000-0000-0000-0000-000000000006") }
                });

            migrationBuilder.CreateIndex(
                name: "i_x_sales_return_items_tenant_id_shop_id_product_sku_id",
                table: "sales_return_items",
                columns: new[] { "tenant_id", "shop_id", "product_sku_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_refund_transactions_tenant_id_shop_id_refund_date",
                table: "refund_transactions",
                columns: new[] { "tenant_id", "shop_id", "refund_date" });

            migrationBuilder.CreateIndex(
                name: "i_x_orders_tenant_id_shop_id_created_at",
                table: "orders",
                columns: new[] { "tenant_id", "shop_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "i_x_order_fulfillments_tenant_id_shop_id_status",
                table: "order_fulfillments",
                columns: new[] { "tenant_id", "shop_id", "status" });

            migrationBuilder.CreateIndex(
                name: "i_x_invoice_items_tenant_id_shop_id_product_id",
                table: "invoice_items",
                columns: new[] { "tenant_id", "shop_id", "product_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_invoice_items_tenant_id_shop_id_product_sku_id",
                table: "invoice_items",
                columns: new[] { "tenant_id", "shop_id", "product_sku_id" });

            migrationBuilder.CreateIndex(
                name: "ix_customer_shop_mappings_tenant_id_shop_id_created_at",
                table: "customer_shop_mappings",
                columns: new[] { "tenant_id", "shop_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "i_x_customer_credit_transactions_tenant_id_shop_id_created_at",
                table: "customer_credit_transactions",
                columns: new[] { "tenant_id", "shop_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "i_x_credit_notes_tenant_id_shop_id_credit_note_date",
                table: "credit_notes",
                columns: new[] { "tenant_id", "shop_id", "credit_note_date" });

            migrationBuilder.CreateIndex(
                name: "i_x_report_exports_requested_by_user_id",
                table: "report_exports",
                column: "requested_by_user_id");

            migrationBuilder.CreateIndex(
                name: "i_x_report_exports_shop_id",
                table: "report_exports",
                column: "shop_id");

            migrationBuilder.CreateIndex(
                name: "ix_report_exports_requester",
                table: "report_exports",
                columns: new[] { "tenant_id", "shop_id", "requested_by_user_id", "requested_at" });

            migrationBuilder.Sql("""
                ALTER TABLE report_exports ENABLE ROW LEVEL SECURITY;
                ALTER TABLE report_exports FORCE ROW LEVEL SECURITY;
                CREATE POLICY report_exports_isolation ON report_exports
                    USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "report_exports");

            migrationBuilder.DropIndex(
                name: "i_x_sales_return_items_tenant_id_shop_id_product_sku_id",
                table: "sales_return_items");

            migrationBuilder.DropIndex(
                name: "i_x_refund_transactions_tenant_id_shop_id_refund_date",
                table: "refund_transactions");

            migrationBuilder.DropIndex(
                name: "i_x_orders_tenant_id_shop_id_created_at",
                table: "orders");

            migrationBuilder.DropIndex(
                name: "i_x_order_fulfillments_tenant_id_shop_id_status",
                table: "order_fulfillments");

            migrationBuilder.DropIndex(
                name: "i_x_invoice_items_tenant_id_shop_id_product_id",
                table: "invoice_items");

            migrationBuilder.DropIndex(
                name: "i_x_invoice_items_tenant_id_shop_id_product_sku_id",
                table: "invoice_items");

            migrationBuilder.DropIndex(
                name: "ix_customer_shop_mappings_tenant_id_shop_id_created_at",
                table: "customer_shop_mappings");

            migrationBuilder.DropIndex(
                name: "i_x_customer_credit_transactions_tenant_id_shop_id_created_at",
                table: "customer_credit_transactions");

            migrationBuilder.DropIndex(
                name: "i_x_credit_notes_tenant_id_shop_id_credit_note_date",
                table: "credit_notes");

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001067"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001167"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001267"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001567"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000168"));
        }
    }
}
