using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional
#pragma warning disable CA1861 // EF-generated constant arrays

namespace Vyapar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddInvoicesAndPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "invoice_payment_instructions",
                table: "shop_settings",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "invoice_terms_text",
                table: "shop_settings",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "document_number_sequences",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    period_key = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    last_value = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_document_number_sequences", x => new { x.tenant_id, x.shop_id, x.document_type, x.period_key });
                    table.CheckConstraint("ck_document_number_sequences_last_value", "last_value >= 0");
                    table.CheckConstraint("ck_document_number_sequences_type", "document_type IN ('invoice','payment')");
                    table.ForeignKey(
                        name: "f_k_document_number_sequences_shops_tenant_id_shop_id",
                        columns: x => new { x.tenant_id, x.shop_id },
                        principalTable: "shops",
                        principalColumns: new[] { "tenant_id", "shop_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "invoice_number_settings",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    prefix = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    minimum_digits = table.Column<int>(type: "integer", nullable: false),
                    suffix_mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    custom_suffix = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    suffix_separator = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    financial_year_start_month = table.Column<int>(type: "integer", nullable: false),
                    reset_every_financial_year = table.Column<bool>(type: "boolean", nullable: false),
                    starting_number = table.Column<long>(type: "bigint", nullable: false),
                    updated_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_invoice_number_settings", x => new { x.tenant_id, x.shop_id });
                    table.CheckConstraint("ck_invoice_number_settings_custom_suffix", "suffix_mode <> 'custom' OR (custom_suffix IS NOT NULL AND length(custom_suffix) > 0)");
                    table.CheckConstraint("ck_invoice_number_settings_digits", "minimum_digits BETWEEN 0 AND 10");
                    table.CheckConstraint("ck_invoice_number_settings_month", "financial_year_start_month BETWEEN 1 AND 12");
                    table.CheckConstraint("ck_invoice_number_settings_reset_suffix", "NOT reset_every_financial_year OR suffix_mode IN ('fy_start_yy','fy_end_yy','fy_full')");
                    table.CheckConstraint("ck_invoice_number_settings_starting_number", "starting_number >= 1");
                    table.CheckConstraint("ck_invoice_number_settings_suffix_mode", "suffix_mode IN ('none','fy_start_yy','fy_end_yy','fy_full','custom')");
                    table.ForeignKey(
                        name: "f_k_invoice_number_settings_shops_tenant_id_shop_id",
                        columns: x => new { x.tenant_id, x.shop_id },
                        principalTable: "shops",
                        principalColumns: new[] { "tenant_id", "shop_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "invoice_numbering_audit",
                columns: table => new
                {
                    invoice_numbering_audit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    period_key = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    previous_values_json = table.Column<string>(type: "jsonb", nullable: true),
                    new_values_json = table.Column<string>(type: "jsonb", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    changed_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_invoice_numbering_audit", x => x.invoice_numbering_audit_id);
                    table.CheckConstraint("ck_invoice_numbering_audit_action", "action IN ('settings_updated','sequence_reset')");
                    table.ForeignKey(
                        name: "f_k_invoice_numbering_audit_shops_tenant_id_shop_id",
                        columns: x => new { x.tenant_id, x.shop_id },
                        principalTable: "shops",
                        principalColumns: new[] { "tenant_id", "shop_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "invoices",
                columns: table => new
                {
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    sequence_key = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    sequence_number = table.Column<long>(type: "bigint", nullable: false),
                    financial_year = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    invoice_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    payment_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    invoice_date = table.Column<DateOnly>(type: "date", nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: false),
                    payment_terms_days = table.Column<int>(type: "integer", nullable: false),
                    payment_terms = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    currency_code = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    place_of_supply_state = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    order_number_snapshot = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    customer_name_snapshot = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    shop_snapshot_json = table.Column<string>(type: "jsonb", nullable: false),
                    customer_snapshot_json = table.Column<string>(type: "jsonb", nullable: false),
                    delivery_address_snapshot = table.Column<string>(type: "jsonb", nullable: true),
                    subtotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    taxable_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    cgst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    sgst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    igst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    adjustment_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    grand_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    amount_paid = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    outstanding_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    terms_and_conditions = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    footer_text = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    payment_instructions = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    show_logo = table.Column<bool>(type: "boolean", nullable: false),
                    document_version = table.Column<int>(type: "integer", nullable: false),
                    pdf_storage_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    pdf_document_version = table.Column<int>(type: "integer", nullable: true),
                    pdf_generated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    cancelled_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cancelled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancellation_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_invoices", x => x.invoice_id);
                    table.UniqueConstraint("a_k_invoices_tenant_id_shop_id_customer_id_invoice_id", x => new { x.tenant_id, x.shop_id, x.customer_id, x.invoice_id });
                    table.UniqueConstraint("a_k_invoices_tenant_id_shop_id_invoice_id", x => new { x.tenant_id, x.shop_id, x.invoice_id });
                    table.UniqueConstraint("a_k_invoices_tenant_id_shop_id_order_id_invoice_id", x => new { x.tenant_id, x.shop_id, x.order_id, x.invoice_id });
                    table.CheckConstraint("ck_invoices_amounts", "subtotal >= 0 AND discount_amount >= 0 AND taxable_amount >= 0 AND cgst_amount >= 0 AND sgst_amount >= 0 AND igst_amount >= 0 AND tax_amount = cgst_amount + sgst_amount + igst_amount AND grand_total >= 0");
                    table.CheckConstraint("ck_invoices_cancellation", "(status = 'cancelled') = (cancelled_at IS NOT NULL AND cancelled_by_user_id IS NOT NULL AND cancellation_reason IS NOT NULL)");
                    table.CheckConstraint("ck_invoices_cancelled_unpaid", "status <> 'cancelled' OR (amount_paid = 0 AND payment_status = 'cancelled')");
                    table.CheckConstraint("ck_invoices_dates", "due_date >= invoice_date");
                    table.CheckConstraint("ck_invoices_document_version", "document_version >= 1");
                    table.CheckConstraint("ck_invoices_paid", "amount_paid >= 0 AND amount_paid <= grand_total AND outstanding_amount = CASE WHEN status = 'cancelled' THEN 0 ELSE grand_total - amount_paid END");
                    table.CheckConstraint("ck_invoices_payment_status", "payment_status IN ('unpaid','partially_paid','paid','cancelled')");
                    table.CheckConstraint("ck_invoices_sequence_number", "sequence_number >= 1");
                    table.CheckConstraint("ck_invoices_status", "status IN ('issued','cancelled')");
                    table.CheckConstraint("ck_invoices_terms", "payment_terms_days BETWEEN 0 AND 365");
                    table.CheckConstraint("ck_invoices_type", "invoice_type IN ('full_order','fulfillment')");
                    table.ForeignKey(
                        name: "f_k_invoices_customer_shop_mappings_tenant_id_customer_id_shop_~",
                        columns: x => new { x.tenant_id, x.customer_id, x.shop_id },
                        principalTable: "customer_shop_mappings",
                        principalColumns: new[] { "tenant_id", "customer_id", "shop_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_invoices_orders_tenant_id_shop_id_order_id",
                        columns: x => new { x.tenant_id, x.shop_id, x.order_id },
                        principalTable: "orders",
                        principalColumns: new[] { "tenant_id", "shop_id", "order_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_invoices_shops_tenant_id_shop_id",
                        columns: x => new { x.tenant_id, x.shop_id },
                        principalTable: "shops",
                        principalColumns: new[] { "tenant_id", "shop_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payment_methods",
                columns: table => new
                {
                    payment_method_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    method_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    method_name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    requires_reference = table.Column<bool>(type: "boolean", nullable: false),
                    is_system = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_payment_methods", x => x.payment_method_id);
                    table.UniqueConstraint("a_k_payment_methods_tenant_id_shop_id_payment_method_id", x => new { x.tenant_id, x.shop_id, x.payment_method_id });
                    table.CheckConstraint("ck_payment_methods_code", "method_code ~ '^[a-z][a-z0-9_]{1,29}$'");
                    table.CheckConstraint("ck_payment_methods_sort_order", "sort_order BETWEEN 0 AND 1000");
                    table.ForeignKey(
                        name: "f_k_payment_methods_shops_tenant_id_shop_id",
                        columns: x => new { x.tenant_id, x.shop_id },
                        principalTable: "shops",
                        principalColumns: new[] { "tenant_id", "shop_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "invoice_adjustments",
                columns: table => new
                {
                    invoice_adjustment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    adjustment_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_invoice_adjustments", x => x.invoice_adjustment_id);
                    table.CheckConstraint("ck_invoice_adjustments_sign", "(adjustment_type = 'discount' AND amount < 0) OR (adjustment_type = 'charge' AND amount > 0) OR (adjustment_type = 'round_off' AND amount <> 0 AND amount > -1 AND amount < 1)");
                    table.CheckConstraint("ck_invoice_adjustments_type", "adjustment_type IN ('discount','charge','round_off')");
                    table.ForeignKey(
                        name: "f_k_invoice_adjustments_invoices_tenant_id_shop_id_invoice_id",
                        columns: x => new { x.tenant_id, x.shop_id, x.invoice_id },
                        principalTable: "invoices",
                        principalColumns: new[] { "tenant_id", "shop_id", "invoice_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "invoice_items",
                columns: table => new
                {
                    invoice_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_fulfillment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    order_fulfillment_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    line_number = table.Column<int>(type: "integer", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_sku_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_name_snapshot = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    sku_code_snapshot = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    variant_snapshot = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    packaging_snapshot = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    unit_name_snapshot = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    hsn_sac_code = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    base_unit_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discount_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    taxable_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    gst_rate = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    is_tax_exempt = table.Column<bool>(type: "boolean", nullable: false),
                    price_mode = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    cgst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    sgst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    igst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    final_line_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    price_snapshot_json = table.Column<string>(type: "jsonb", nullable: true),
                    tax_snapshot_json = table.Column<string>(type: "jsonb", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_invoice_items", x => x.invoice_item_id);
                    table.CheckConstraint("ck_invoice_items_amounts", "base_unit_price >= 0 AND unit_price >= 0 AND discount_amount >= 0 AND taxable_amount >= 0 AND cgst_amount >= 0 AND sgst_amount >= 0 AND igst_amount >= 0 AND tax_amount = cgst_amount + sgst_amount + igst_amount AND final_line_amount >= 0");
                    table.CheckConstraint("ck_invoice_items_fulfillment", "(order_fulfillment_id IS NULL) = (order_fulfillment_item_id IS NULL)");
                    table.CheckConstraint("ck_invoice_items_line_number", "line_number > 0");
                    table.CheckConstraint("ck_invoice_items_price_mode", "price_mode IN ('inclusive','exclusive')");
                    table.CheckConstraint("ck_invoice_items_quantity", "quantity > 0");
                    table.CheckConstraint("ck_invoice_items_rate", "gst_rate BETWEEN 0 AND 100");
                    table.ForeignKey(
                        name: "f_k_invoice_items_invoices_tenant_id_shop_id_order_id_invoice_id",
                        columns: x => new { x.tenant_id, x.shop_id, x.order_id, x.invoice_id },
                        principalTable: "invoices",
                        principalColumns: new[] { "tenant_id", "shop_id", "order_id", "invoice_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_invoice_items_order_fulfillment_items_order_fulfillment_ite~",
                        column: x => x.order_fulfillment_item_id,
                        principalTable: "order_fulfillment_items",
                        principalColumn: "order_fulfillment_item_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_invoice_items_order_fulfillments_tenant_id_shop_id_order_id~",
                        columns: x => new { x.tenant_id, x.shop_id, x.order_id, x.order_fulfillment_id },
                        principalTable: "order_fulfillments",
                        principalColumns: new[] { "tenant_id", "shop_id", "order_id", "order_fulfillment_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_invoice_items_order_items_tenant_id_shop_id_order_id_order_~",
                        columns: x => new { x.tenant_id, x.shop_id, x.order_id, x.order_item_id },
                        principalTable: "order_items",
                        principalColumns: new[] { "tenant_id", "shop_id", "order_id", "order_item_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "invoice_status_history",
                columns: table => new
                {
                    invoice_status_history_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    previous_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    new_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    previous_payment_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    new_payment_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    amount_paid = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    outstanding_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    remark = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    changed_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_invoice_status_history", x => x.invoice_status_history_id);
                    table.CheckConstraint("ck_invoice_status_history_payment_status", "new_payment_status IN ('unpaid','partially_paid','paid','cancelled') AND (previous_payment_status IS NULL OR previous_payment_status IN ('unpaid','partially_paid','paid','cancelled'))");
                    table.CheckConstraint("ck_invoice_status_history_status", "new_status IN ('issued','cancelled') AND (previous_status IS NULL OR previous_status IN ('issued','cancelled'))");
                    table.ForeignKey(
                        name: "f_k_invoice_status_history_invoices_tenant_id_shop_id_invoice_id",
                        columns: x => new { x.tenant_id, x.shop_id, x.invoice_id },
                        principalTable: "invoices",
                        principalColumns: new[] { "tenant_id", "shop_id", "invoice_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payments",
                columns: table => new
                {
                    payment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payment_number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    payment_method_id = table.Column<Guid>(type: "uuid", nullable: false),
                    method_code_snapshot = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    method_name_snapshot = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    currency_code = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    allocated_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    unallocated_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    payment_date = table.Column<DateOnly>(type: "date", nullable: false),
                    reference_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    is_advance = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    received_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recorded_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reversed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reversed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reversal_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_payments", x => x.payment_id);
                    table.UniqueConstraint("a_k_payments_tenant_id_shop_id_customer_id_payment_id", x => new { x.tenant_id, x.shop_id, x.customer_id, x.payment_id });
                    table.CheckConstraint("ck_payments_amounts", "amount > 0 AND allocated_amount >= 0 AND allocated_amount <= amount AND unallocated_amount = amount - allocated_amount");
                    table.CheckConstraint("ck_payments_reversal", "(status = 'reversed') = (reversed_at IS NOT NULL AND reversed_by_user_id IS NOT NULL AND reversal_reason IS NOT NULL)");
                    table.CheckConstraint("ck_payments_reversed_unallocated", "status <> 'reversed' OR allocated_amount = 0");
                    table.CheckConstraint("ck_payments_status", "status IN ('recorded','reversed')");
                    table.ForeignKey(
                        name: "f_k_payments_customer_shop_mappings_tenant_id_customer_id_shop_~",
                        columns: x => new { x.tenant_id, x.customer_id, x.shop_id },
                        principalTable: "customer_shop_mappings",
                        principalColumns: new[] { "tenant_id", "customer_id", "shop_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_payments_payment_methods_tenant_id_shop_id_payment_method_id",
                        columns: x => new { x.tenant_id, x.shop_id, x.payment_method_id },
                        principalTable: "payment_methods",
                        principalColumns: new[] { "tenant_id", "shop_id", "payment_method_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payment_allocations",
                columns: table => new
                {
                    payment_allocation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    reverses_allocation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_payment_allocations", x => x.payment_allocation_id);
                    table.CheckConstraint("ck_payment_allocations_amount", "(reverses_allocation_id IS NULL AND amount > 0) OR (reverses_allocation_id IS NOT NULL AND amount < 0 AND reason IS NOT NULL)");
                    table.ForeignKey(
                        name: "f_k_payment_allocations_invoices_tenant_id_shop_id_customer_id_~",
                        columns: x => new { x.tenant_id, x.shop_id, x.customer_id, x.invoice_id },
                        principalTable: "invoices",
                        principalColumns: new[] { "tenant_id", "shop_id", "customer_id", "invoice_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_payment_allocations_payment_allocations_reverses_allocation~",
                        column: x => x.reverses_allocation_id,
                        principalTable: "payment_allocations",
                        principalColumn: "payment_allocation_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_payment_allocations_payments_tenant_id_shop_id_customer_id_~",
                        columns: x => new { x.tenant_id, x.shop_id, x.customer_id, x.payment_id },
                        principalTable: "payments",
                        principalColumns: new[] { "tenant_id", "shop_id", "customer_id", "payment_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "permissions",
                columns: new[] { "permission_id", "created_at", "permission_code", "permission_name" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-000000000152"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "invoices.cancel", "invoices cancel" },
                    { new Guid("00000000-0000-0000-0000-000000000153"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "invoices.numbering.manage", "invoices numbering manage" },
                    { new Guid("00000000-0000-0000-0000-000000000154"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "payments.view", "payments view" },
                    { new Guid("00000000-0000-0000-0000-000000000155"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "payments.reverse", "payments reverse" },
                    { new Guid("00000000-0000-0000-0000-000000000156"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "payment_methods.manage", "payment_methods manage" }
                });

            migrationBuilder.InsertData(
                table: "role_permissions",
                columns: new[] { "role_permission_id", "permission_id", "role_id" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-000000001051"), new Guid("00000000-0000-0000-0000-000000000152"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001052"), new Guid("00000000-0000-0000-0000-000000000153"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001053"), new Guid("00000000-0000-0000-0000-000000000154"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001054"), new Guid("00000000-0000-0000-0000-000000000155"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001055"), new Guid("00000000-0000-0000-0000-000000000156"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001151"), new Guid("00000000-0000-0000-0000-000000000152"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001152"), new Guid("00000000-0000-0000-0000-000000000153"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001153"), new Guid("00000000-0000-0000-0000-000000000154"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001154"), new Guid("00000000-0000-0000-0000-000000000155"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001155"), new Guid("00000000-0000-0000-0000-000000000156"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001251"), new Guid("00000000-0000-0000-0000-000000000152"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001252"), new Guid("00000000-0000-0000-0000-000000000153"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001253"), new Guid("00000000-0000-0000-0000-000000000154"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001254"), new Guid("00000000-0000-0000-0000-000000000155"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001255"), new Guid("00000000-0000-0000-0000-000000000156"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001353"), new Guid("00000000-0000-0000-0000-000000000154"), new Guid("00000000-0000-0000-0000-000000000004") }
                });

            migrationBuilder.CreateIndex(
                name: "i_x_invoice_adjustments_tenant_id_shop_id_invoice_id",
                table: "invoice_adjustments",
                columns: new[] { "tenant_id", "shop_id", "invoice_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_invoice_items_order_fulfillment_item_id",
                table: "invoice_items",
                column: "order_fulfillment_item_id");

            migrationBuilder.CreateIndex(
                name: "i_x_invoice_items_tenant_id_shop_id_invoice_id_line_number",
                table: "invoice_items",
                columns: new[] { "tenant_id", "shop_id", "invoice_id", "line_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "i_x_invoice_items_tenant_id_shop_id_order_id_invoice_id",
                table: "invoice_items",
                columns: new[] { "tenant_id", "shop_id", "order_id", "invoice_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_invoice_items_tenant_id_shop_id_order_id_order_fulfillment_~",
                table: "invoice_items",
                columns: new[] { "tenant_id", "shop_id", "order_id", "order_fulfillment_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_invoice_items_tenant_id_shop_id_order_id_order_item_id",
                table: "invoice_items",
                columns: new[] { "tenant_id", "shop_id", "order_id", "order_item_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_invoice_numbering_audit_tenant_id_shop_id_changed_at",
                table: "invoice_numbering_audit",
                columns: new[] { "tenant_id", "shop_id", "changed_at" });

            migrationBuilder.CreateIndex(
                name: "i_x_invoice_status_history_tenant_id_shop_id_invoice_id_changed~",
                table: "invoice_status_history",
                columns: new[] { "tenant_id", "shop_id", "invoice_id", "changed_at" });

            migrationBuilder.CreateIndex(
                name: "i_x_invoices_tenant_id_customer_id_shop_id",
                table: "invoices",
                columns: new[] { "tenant_id", "customer_id", "shop_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_invoices_tenant_id_shop_id_customer_id_invoice_date",
                table: "invoices",
                columns: new[] { "tenant_id", "shop_id", "customer_id", "invoice_date" });

            migrationBuilder.CreateIndex(
                name: "i_x_invoices_tenant_id_shop_id_invoice_date",
                table: "invoices",
                columns: new[] { "tenant_id", "shop_id", "invoice_date" });

            migrationBuilder.CreateIndex(
                name: "i_x_invoices_tenant_id_shop_id_payment_status_due_date",
                table: "invoices",
                columns: new[] { "tenant_id", "shop_id", "payment_status", "due_date" });

            migrationBuilder.CreateIndex(
                name: "i_x_invoices_tenant_id_shop_id_sequence_key_sequence_number",
                table: "invoices",
                columns: new[] { "tenant_id", "shop_id", "sequence_key", "sequence_number" });

            migrationBuilder.CreateIndex(
                name: "ux_invoices_one_issued_full_order",
                table: "invoices",
                columns: new[] { "tenant_id", "shop_id", "order_id" },
                unique: true,
                filter: "invoice_type = 'full_order' AND status = 'issued'");

            migrationBuilder.CreateIndex(
                name: "ux_invoices_shop_invoice_number",
                table: "invoices",
                columns: new[] { "tenant_id", "shop_id", "invoice_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "i_x_payment_allocations_tenant_id_shop_id_customer_id_invoice_id",
                table: "payment_allocations",
                columns: new[] { "tenant_id", "shop_id", "customer_id", "invoice_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_payment_allocations_tenant_id_shop_id_customer_id_payment_id",
                table: "payment_allocations",
                columns: new[] { "tenant_id", "shop_id", "customer_id", "payment_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_payment_allocations_tenant_id_shop_id_invoice_id",
                table: "payment_allocations",
                columns: new[] { "tenant_id", "shop_id", "invoice_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_payment_allocations_tenant_id_shop_id_payment_id",
                table: "payment_allocations",
                columns: new[] { "tenant_id", "shop_id", "payment_id" });

            migrationBuilder.CreateIndex(
                name: "ux_payment_allocations_one_reversal",
                table: "payment_allocations",
                column: "reverses_allocation_id",
                unique: true,
                filter: "reverses_allocation_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_payment_methods_shop_code",
                table: "payment_methods",
                columns: new[] { "tenant_id", "shop_id", "method_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "i_x_payments_tenant_id_customer_id_shop_id",
                table: "payments",
                columns: new[] { "tenant_id", "customer_id", "shop_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_payments_tenant_id_shop_id_customer_id_payment_date",
                table: "payments",
                columns: new[] { "tenant_id", "shop_id", "customer_id", "payment_date" });

            migrationBuilder.CreateIndex(
                name: "i_x_payments_tenant_id_shop_id_payment_date",
                table: "payments",
                columns: new[] { "tenant_id", "shop_id", "payment_date" });

            migrationBuilder.CreateIndex(
                name: "i_x_payments_tenant_id_shop_id_payment_method_id",
                table: "payments",
                columns: new[] { "tenant_id", "shop_id", "payment_method_id" });

            migrationBuilder.CreateIndex(
                name: "ux_payments_shop_payment_number",
                table: "payments",
                columns: new[] { "tenant_id", "shop_id", "payment_number" },
                unique: true);

            // Invoice numbering moves from shop_settings to invoice_number_settings. Existing prefixes are kept and an
            // existing "next invoice number" seeds the current financial year's sequence before the old columns go.
            migrationBuilder.Sql("""
                INSERT INTO invoice_number_settings
                    (tenant_id, shop_id, prefix, minimum_digits, suffix_mode, custom_suffix, suffix_separator,
                     financial_year_start_month, reset_every_financial_year, starting_number, updated_by_user_id, created_at, updated_at)
                SELECT tenant_id, shop_id, upper(left(coalesce(nullif(btrim(invoice_prefix), ''), 'INV-'), 20)), 0, 'fy_start_yy', NULL, '-',
                       4, TRUE, 1, NULL, now(), now()
                FROM shop_settings;

                INSERT INTO document_number_sequences (tenant_id, shop_id, document_type, period_key, last_value)
                SELECT s.tenant_id, s.shop_id, 'invoice', fy.start_year::text || '-' || lpad(((fy.start_year + 1) % 100)::text, 2, '0'), s.invoice_sequence
                FROM shop_settings s
                CROSS JOIN LATERAL (SELECT CASE WHEN extract(month FROM now()) >= 4
                                                THEN extract(year FROM now())::int
                                                ELSE extract(year FROM now())::int - 1 END AS start_year) fy
                WHERE s.invoice_sequence > 0;
                """);

            migrationBuilder.DropColumn(
                name: "invoice_prefix",
                table: "shop_settings");

            migrationBuilder.DropColumn(
                name: "invoice_sequence",
                table: "shop_settings");

            // Financial records are never deleted or rewritten.
            migrationBuilder.Sql("""
                CREATE FUNCTION billing_reject_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION '% on % is not allowed: billing records are kept; use cancellation or reversal records instead', TG_OP, TG_TABLE_NAME
                        USING ERRCODE = 'restrict_violation';
                END $$;

                CREATE TRIGGER trg_invoice_items_append_only BEFORE UPDATE OR DELETE ON invoice_items
                    FOR EACH ROW EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_invoice_adjustments_append_only BEFORE UPDATE OR DELETE ON invoice_adjustments
                    FOR EACH ROW EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_invoice_status_history_append_only BEFORE UPDATE OR DELETE ON invoice_status_history
                    FOR EACH ROW EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_payment_allocations_append_only BEFORE UPDATE OR DELETE ON payment_allocations
                    FOR EACH ROW EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_invoice_numbering_audit_append_only BEFORE UPDATE OR DELETE ON invoice_numbering_audit
                    FOR EACH ROW EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_invoices_no_delete BEFORE DELETE ON invoices
                    FOR EACH ROW EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_payments_no_delete BEFORE DELETE ON payments
                    FOR EACH ROW EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_payment_methods_no_delete BEFORE DELETE ON payment_methods
                    FOR EACH ROW EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_invoice_number_settings_no_delete BEFORE DELETE ON invoice_number_settings
                    FOR EACH ROW EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_invoice_items_no_truncate BEFORE TRUNCATE ON invoice_items
                    FOR EACH STATEMENT EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_invoice_adjustments_no_truncate BEFORE TRUNCATE ON invoice_adjustments
                    FOR EACH STATEMENT EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_invoice_status_history_no_truncate BEFORE TRUNCATE ON invoice_status_history
                    FOR EACH STATEMENT EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_payment_allocations_no_truncate BEFORE TRUNCATE ON payment_allocations
                    FOR EACH STATEMENT EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_invoice_numbering_audit_no_truncate BEFORE TRUNCATE ON invoice_numbering_audit
                    FOR EACH STATEMENT EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_invoices_no_truncate BEFORE TRUNCATE ON invoices
                    FOR EACH STATEMENT EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_payments_no_truncate BEFORE TRUNCATE ON payments
                    FOR EACH STATEMENT EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_payment_methods_no_truncate BEFORE TRUNCATE ON payment_methods
                    FOR EACH STATEMENT EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_invoice_number_settings_no_truncate BEFORE TRUNCATE ON invoice_number_settings
                    FOR EACH STATEMENT EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_document_number_sequences_no_truncate BEFORE TRUNCATE ON document_number_sequences
                    FOR EACH STATEMENT EXECUTE FUNCTION billing_reject_change();

                -- An issued invoice's number, parties, snapshots and amounts are frozen. Only payment totals and status,
                -- cancellation details and PDF bookkeeping may change, and a cancelled invoice stays cancelled.
                CREATE FUNCTION invoices_protect_issued_values() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF (NEW.tenant_id, NEW.shop_id, NEW.customer_id, NEW.order_id, NEW.invoice_number, NEW.sequence_key, NEW.sequence_number, NEW.financial_year, NEW.invoice_type, NEW.invoice_date, NEW.due_date, NEW.payment_terms_days, NEW.payment_terms, NEW.currency_code, NEW.place_of_supply_state, NEW.order_number_snapshot, NEW.customer_name_snapshot, NEW.shop_snapshot_json, NEW.customer_snapshot_json, NEW.delivery_address_snapshot, NEW.subtotal, NEW.discount_amount, NEW.taxable_amount, NEW.cgst_amount, NEW.sgst_amount, NEW.igst_amount, NEW.tax_amount, NEW.adjustment_amount, NEW.grand_total, NEW.notes, NEW.terms_and_conditions, NEW.footer_text, NEW.payment_instructions, NEW.show_logo, NEW.created_by_user_id, NEW.created_at)
                       IS DISTINCT FROM (OLD.tenant_id, OLD.shop_id, OLD.customer_id, OLD.order_id, OLD.invoice_number, OLD.sequence_key, OLD.sequence_number, OLD.financial_year, OLD.invoice_type, OLD.invoice_date, OLD.due_date, OLD.payment_terms_days, OLD.payment_terms, OLD.currency_code, OLD.place_of_supply_state, OLD.order_number_snapshot, OLD.customer_name_snapshot, OLD.shop_snapshot_json, OLD.customer_snapshot_json, OLD.delivery_address_snapshot, OLD.subtotal, OLD.discount_amount, OLD.taxable_amount, OLD.cgst_amount, OLD.sgst_amount, OLD.igst_amount, OLD.tax_amount, OLD.adjustment_amount, OLD.grand_total, OLD.notes, OLD.terms_and_conditions, OLD.footer_text, OLD.payment_instructions, OLD.show_logo, OLD.created_by_user_id, OLD.created_at) THEN
                        RAISE EXCEPTION 'Issued invoice % cannot be rewritten; cancel it and issue a new invoice', OLD.invoice_number
                            USING ERRCODE = 'restrict_violation';
                    END IF;
                    IF OLD.status = 'cancelled' AND (NEW.status <> 'cancelled' OR NEW.amount_paid <> 0
                        OR (NEW.cancelled_at, NEW.cancelled_by_user_id, NEW.cancellation_reason)
                           IS DISTINCT FROM (OLD.cancelled_at, OLD.cancelled_by_user_id, OLD.cancellation_reason)) THEN
                        RAISE EXCEPTION 'Cancelled invoice % cannot be changed', OLD.invoice_number USING ERRCODE = 'restrict_violation';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER trg_invoices_protect_issued_values BEFORE UPDATE ON invoices
                    FOR EACH ROW EXECUTE FUNCTION invoices_protect_issued_values();

                -- A payment's amount and details never change; a reversed payment stays reversed.
                CREATE FUNCTION payments_protect_recorded_values() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF (NEW.tenant_id, NEW.shop_id, NEW.customer_id, NEW.payment_number, NEW.payment_method_id, NEW.method_code_snapshot, NEW.method_name_snapshot, NEW.currency_code, NEW.amount, NEW.payment_date, NEW.reference_number, NEW.notes, NEW.is_advance, NEW.received_by_user_id, NEW.recorded_by_user_id, NEW.recorded_at)
                       IS DISTINCT FROM (OLD.tenant_id, OLD.shop_id, OLD.customer_id, OLD.payment_number, OLD.payment_method_id, OLD.method_code_snapshot, OLD.method_name_snapshot, OLD.currency_code, OLD.amount, OLD.payment_date, OLD.reference_number, OLD.notes, OLD.is_advance, OLD.received_by_user_id, OLD.recorded_by_user_id, OLD.recorded_at) THEN
                        RAISE EXCEPTION 'Payment % cannot be rewritten; reverse it and record a new payment', OLD.payment_number
                            USING ERRCODE = 'restrict_violation';
                    END IF;
                    IF OLD.status = 'reversed' AND NEW.status <> 'reversed' THEN
                        RAISE EXCEPTION 'Reversed payment % cannot be reinstated', OLD.payment_number USING ERRCODE = 'restrict_violation';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER trg_payments_protect_recorded_values BEFORE UPDATE ON payments
                    FOR EACH ROW EXECUTE FUNCTION payments_protect_recorded_values();

                -- Second line of defence behind the order row lock: issued invoices never bill more than the ordered
                -- quantity of a line, or more than the recorded fulfilled quantity of a fulfillment line.
                CREATE FUNCTION invoice_items_check_quantity() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE
                    billed numeric;
                    allowed numeric;
                BEGIN
                    SELECT quantity INTO allowed FROM order_items WHERE order_item_id = NEW.order_item_id;
                    SELECT coalesce(sum(ii.quantity), 0) INTO billed
                    FROM invoice_items ii JOIN invoices i ON i.invoice_id = ii.invoice_id
                    WHERE ii.order_item_id = NEW.order_item_id AND i.status = 'issued';
                    IF billed + NEW.quantity > allowed THEN
                        RAISE EXCEPTION 'invoice_quantity_exceeded: order item %', NEW.order_item_id;
                    END IF;
                    IF NEW.order_fulfillment_item_id IS NOT NULL THEN
                        SELECT fulfilled_quantity INTO allowed FROM order_fulfillment_items
                        WHERE order_fulfillment_item_id = NEW.order_fulfillment_item_id;
                        SELECT coalesce(sum(ii.quantity), 0) INTO billed
                        FROM invoice_items ii JOIN invoices i ON i.invoice_id = ii.invoice_id
                        WHERE ii.order_fulfillment_item_id = NEW.order_fulfillment_item_id AND i.status = 'issued';
                        IF billed + NEW.quantity > allowed THEN
                            RAISE EXCEPTION 'invoice_quantity_exceeded: fulfillment item %', NEW.order_fulfillment_item_id;
                        END IF;
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER trg_invoice_items_check_quantity BEFORE INSERT ON invoice_items
                    FOR EACH ROW EXECUTE FUNCTION invoice_items_check_quantity();
                """);

            migrationBuilder.Sql("""
                ALTER TABLE invoice_number_settings ENABLE ROW LEVEL SECURITY;
                ALTER TABLE invoice_number_settings FORCE ROW LEVEL SECURITY;
                CREATE POLICY invoice_number_settings_isolation ON invoice_number_settings
                    USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE document_number_sequences ENABLE ROW LEVEL SECURITY;
                ALTER TABLE document_number_sequences FORCE ROW LEVEL SECURITY;
                CREATE POLICY document_number_sequences_isolation ON document_number_sequences
                    USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE invoices ENABLE ROW LEVEL SECURITY;
                ALTER TABLE invoices FORCE ROW LEVEL SECURITY;
                CREATE POLICY invoices_isolation ON invoices
                    USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE payment_methods ENABLE ROW LEVEL SECURITY;
                ALTER TABLE payment_methods FORCE ROW LEVEL SECURITY;
                CREATE POLICY payment_methods_isolation ON payment_methods
                    USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE payments ENABLE ROW LEVEL SECURITY;
                ALTER TABLE payments FORCE ROW LEVEL SECURITY;
                CREATE POLICY payments_isolation ON payments
                    USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE invoice_items ENABLE ROW LEVEL SECURITY;
                ALTER TABLE invoice_items FORCE ROW LEVEL SECURITY;
                CREATE POLICY invoice_items_read ON invoice_items FOR SELECT USING (tenant_id = current_tenant_id());
                CREATE POLICY invoice_items_append ON invoice_items FOR INSERT WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE invoice_adjustments ENABLE ROW LEVEL SECURITY;
                ALTER TABLE invoice_adjustments FORCE ROW LEVEL SECURITY;
                CREATE POLICY invoice_adjustments_read ON invoice_adjustments FOR SELECT USING (tenant_id = current_tenant_id());
                CREATE POLICY invoice_adjustments_append ON invoice_adjustments FOR INSERT WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE invoice_status_history ENABLE ROW LEVEL SECURITY;
                ALTER TABLE invoice_status_history FORCE ROW LEVEL SECURITY;
                CREATE POLICY invoice_status_history_read ON invoice_status_history FOR SELECT USING (tenant_id = current_tenant_id());
                CREATE POLICY invoice_status_history_append ON invoice_status_history FOR INSERT WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE payment_allocations ENABLE ROW LEVEL SECURITY;
                ALTER TABLE payment_allocations FORCE ROW LEVEL SECURITY;
                CREATE POLICY payment_allocations_read ON payment_allocations FOR SELECT USING (tenant_id = current_tenant_id());
                CREATE POLICY payment_allocations_append ON payment_allocations FOR INSERT WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE invoice_numbering_audit ENABLE ROW LEVEL SECURITY;
                ALTER TABLE invoice_numbering_audit FORCE ROW LEVEL SECURITY;
                CREATE POLICY invoice_numbering_audit_read ON invoice_numbering_audit FOR SELECT USING (tenant_id = current_tenant_id());
                CREATE POLICY invoice_numbering_audit_append ON invoice_numbering_audit FOR INSERT WITH CHECK (tenant_id = current_tenant_id());
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION IF EXISTS invoice_items_check_quantity() CASCADE;
                DROP FUNCTION IF EXISTS payments_protect_recorded_values() CASCADE;
                DROP FUNCTION IF EXISTS invoices_protect_issued_values() CASCADE;
                DROP FUNCTION IF EXISTS billing_reject_change() CASCADE;
                """);

            migrationBuilder.AddColumn<string>(
                name: "invoice_prefix",
                table: "shop_settings",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "invoice_sequence",
                table: "shop_settings",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.Sql("""
                UPDATE shop_settings s SET invoice_prefix = n.prefix
                FROM invoice_number_settings n WHERE n.tenant_id = s.tenant_id AND n.shop_id = s.shop_id;
                """);

            migrationBuilder.DropTable(
                name: "document_number_sequences");

            migrationBuilder.DropTable(
                name: "invoice_adjustments");

            migrationBuilder.DropTable(
                name: "invoice_items");

            migrationBuilder.DropTable(
                name: "invoice_number_settings");

            migrationBuilder.DropTable(
                name: "invoice_numbering_audit");

            migrationBuilder.DropTable(
                name: "invoice_status_history");

            migrationBuilder.DropTable(
                name: "payment_allocations");

            migrationBuilder.DropTable(
                name: "invoices");

            migrationBuilder.DropTable(
                name: "payments");

            migrationBuilder.DropTable(
                name: "payment_methods");

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001051"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001052"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001053"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001054"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001055"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001151"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001152"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001153"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001154"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001155"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001251"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001252"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001253"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001254"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001255"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001353"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000152"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000153"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000154"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000155"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000156"));

            migrationBuilder.DropColumn(
                name: "invoice_payment_instructions",
                table: "shop_settings");

            migrationBuilder.DropColumn(
                name: "invoice_terms_text",
                table: "shop_settings");

        }
    }
}
