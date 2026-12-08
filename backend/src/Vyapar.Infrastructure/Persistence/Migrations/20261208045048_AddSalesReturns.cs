using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional
#pragma warning disable CA1861 // Avoid constant arrays as arguments

namespace Vyapar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSalesReturns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_document_number_sequences_type",
                table: "document_number_sequences");

            migrationBuilder.AddUniqueConstraint(
                name: "a_k_invoice_items_tenant_id_shop_id_invoice_id_invoice_item_id",
                table: "invoice_items",
                columns: new[] { "tenant_id", "shop_id", "invoice_id", "invoice_item_id" });

            migrationBuilder.CreateTable(
                name: "sales_returns",
                columns: table => new
                {
                    sales_return_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    return_number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_number_snapshot = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    customer_name_snapshot = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    return_date = table.Column<DateOnly>(type: "date", nullable: false),
                    reason_code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    remarks = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    gst_treatment = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    taxable_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    cgst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    sgst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    igst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    resolved_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    inventory_status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    approved_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    rejected_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    rejected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    rejection_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    completed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancelled_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cancelled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancellation_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_sales_returns", x => x.sales_return_id);
                    table.UniqueConstraint("a_k_sales_returns_tenant_id_shop_id_invoice_id_sales_return_id", x => new { x.tenant_id, x.shop_id, x.invoice_id, x.sales_return_id });
                    table.UniqueConstraint("a_k_sales_returns_tenant_id_shop_id_sales_return_id", x => new { x.tenant_id, x.shop_id, x.sales_return_id });
                    table.CheckConstraint("ck_sales_returns_amounts", "taxable_amount >= 0 AND cgst_amount >= 0 AND sgst_amount >= 0 AND igst_amount >= 0 AND tax_amount = cgst_amount + sgst_amount + igst_amount AND total_amount = taxable_amount + tax_amount");
                    table.CheckConstraint("ck_sales_returns_approval", "status NOT IN ('approved','completed') OR (approved_at IS NOT NULL AND approved_by_user_id IS NOT NULL)");
                    table.CheckConstraint("ck_sales_returns_cancellation", "(status = 'cancelled') = (cancelled_at IS NOT NULL AND cancelled_by_user_id IS NOT NULL AND cancellation_reason IS NOT NULL)");
                    table.CheckConstraint("ck_sales_returns_completion", "(status = 'completed') = (completed_at IS NOT NULL AND completed_by_user_id IS NOT NULL AND resolved_amount = total_amount AND inventory_status IS NOT NULL)");
                    table.CheckConstraint("ck_sales_returns_gst_treatment", "gst_treatment IN ('reverse_gst','value_only')");
                    table.CheckConstraint("ck_sales_returns_inventory_status", "inventory_status IS NULL OR inventory_status IN ('not_tracked','pending_inventory_module','applied')");
                    table.CheckConstraint("ck_sales_returns_reason", "reason_code IN ('damaged','defective','wrong_item','quality_issue','expired','excess_quantity','customer_changed_mind','other')");
                    table.CheckConstraint("ck_sales_returns_rejection", "(status = 'rejected') = (rejected_at IS NOT NULL AND rejected_by_user_id IS NOT NULL AND rejection_reason IS NOT NULL)");
                    table.CheckConstraint("ck_sales_returns_resolved", "resolved_amount >= 0 AND resolved_amount <= total_amount");
                    table.CheckConstraint("ck_sales_returns_resolved_after_approval", "resolved_amount = 0 OR status IN ('approved','completed')");
                    table.CheckConstraint("ck_sales_returns_status", "status IN ('draft','pending_approval','approved','rejected','completed','cancelled')");
                    table.ForeignKey(
                        name: "f_k_sales_returns_invoices_tenant_id_shop_id_customer_id_invoic~",
                        columns: x => new { x.tenant_id, x.shop_id, x.customer_id, x.invoice_id },
                        principalTable: "invoices",
                        principalColumns: new[] { "tenant_id", "shop_id", "customer_id", "invoice_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_sales_returns_invoices_tenant_id_shop_id_order_id_invoice_id",
                        columns: x => new { x.tenant_id, x.shop_id, x.order_id, x.invoice_id },
                        principalTable: "invoices",
                        principalColumns: new[] { "tenant_id", "shop_id", "order_id", "invoice_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_sales_returns_shops_tenant_id_shop_id",
                        columns: x => new { x.tenant_id, x.shop_id },
                        principalTable: "shops",
                        principalColumns: new[] { "tenant_id", "shop_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "credit_notes",
                columns: table => new
                {
                    credit_note_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    credit_note_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    sequence_key = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    sequence_number = table.Column<long>(type: "bigint", nullable: false),
                    financial_year = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    sales_return_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_number_snapshot = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    invoice_date_snapshot = table.Column<DateOnly>(type: "date", nullable: false),
                    return_number_snapshot = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    credit_note_date = table.Column<DateOnly>(type: "date", nullable: false),
                    reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    gst_treatment = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    place_of_supply_state = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    currency_code = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    shop_snapshot_json = table.Column<string>(type: "jsonb", nullable: false),
                    customer_snapshot_json = table.Column<string>(type: "jsonb", nullable: false),
                    taxable_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    cgst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    sgst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    igst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    show_logo = table.Column<bool>(type: "boolean", nullable: false),
                    footer_text = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    pdf_storage_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    pdf_document_version = table.Column<int>(type: "integer", nullable: true),
                    pdf_generated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    document_version = table.Column<int>(type: "integer", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_credit_notes", x => x.credit_note_id);
                    table.UniqueConstraint("a_k_credit_notes_tenant_id_shop_id_credit_note_id", x => new { x.tenant_id, x.shop_id, x.credit_note_id });
                    table.CheckConstraint("ck_credit_notes_amounts", "taxable_amount >= 0 AND cgst_amount >= 0 AND sgst_amount >= 0 AND igst_amount >= 0 AND tax_amount = cgst_amount + sgst_amount + igst_amount AND total_amount = taxable_amount + tax_amount AND total_amount > 0");
                    table.CheckConstraint("ck_credit_notes_document_version", "document_version >= 1");
                    table.CheckConstraint("ck_credit_notes_gst_treatment", "gst_treatment IN ('reverse_gst','value_only')");
                    table.CheckConstraint("ck_credit_notes_sequence_number", "sequence_number >= 1");
                    table.CheckConstraint("ck_credit_notes_value_only_tax", "gst_treatment <> 'value_only' OR tax_amount = 0");
                    table.ForeignKey(
                        name: "f_k_credit_notes_sales_returns_tenant_id_shop_id_invoice_id_sal~",
                        columns: x => new { x.tenant_id, x.shop_id, x.invoice_id, x.sales_return_id },
                        principalTable: "sales_returns",
                        principalColumns: new[] { "tenant_id", "shop_id", "invoice_id", "sales_return_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sales_return_approvals",
                columns: table => new
                {
                    sales_return_approval_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sales_return_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    previous_status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    new_status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    remark = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    acted_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    acted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_sales_return_approvals", x => x.sales_return_approval_id);
                    table.CheckConstraint("ck_sales_return_approvals_action", "action IN ('created','updated','submitted','approved','rejected','cancelled','completed','credit_note_issued','refunded','credited','replaced','stock_disposed','attachment_added')");
                    table.ForeignKey(
                        name: "f_k_sales_return_approvals_sales_returns_tenant_id_shop_id_sale~",
                        columns: x => new { x.tenant_id, x.shop_id, x.sales_return_id },
                        principalTable: "sales_returns",
                        principalColumns: new[] { "tenant_id", "shop_id", "sales_return_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sales_return_attachments",
                columns: table => new
                {
                    sales_return_attachment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sales_return_id = table.Column<Guid>(type: "uuid", nullable: false),
                    storage_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    content_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    uploaded_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    uploaded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_sales_return_attachments", x => x.sales_return_attachment_id);
                    table.CheckConstraint("ck_sales_return_attachments_size", "size_bytes > 0");
                    table.ForeignKey(
                        name: "f_k_sales_return_attachments_sales_returns_tenant_id_shop_id_sa~",
                        columns: x => new { x.tenant_id, x.shop_id, x.sales_return_id },
                        principalTable: "sales_returns",
                        principalColumns: new[] { "tenant_id", "shop_id", "sales_return_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sales_return_items",
                columns: table => new
                {
                    sales_return_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sales_return_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_sku_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_name_snapshot = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    sku_code_snapshot = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    unit_name_snapshot = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    hsn_sac_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    taxable_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    gst_rate = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    is_tax_exempt = table.Column<bool>(type: "boolean", nullable: false),
                    cgst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    sgst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    igst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    reported_condition = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    remarks = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    tax_snapshot_json = table.Column<string>(type: "jsonb", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_sales_return_items", x => x.sales_return_item_id);
                    table.UniqueConstraint("a_k_sales_return_items_tenant_id_shop_id_sales_return_id_sales_~", x => new { x.tenant_id, x.shop_id, x.sales_return_id, x.sales_return_item_id });
                    table.UniqueConstraint("a_k_sales_return_items_tenant_id_shop_id_sales_return_item_id", x => new { x.tenant_id, x.shop_id, x.sales_return_item_id });
                    table.CheckConstraint("ck_sales_return_items_amounts", "unit_price >= 0 AND taxable_amount >= 0 AND cgst_amount >= 0 AND sgst_amount >= 0 AND igst_amount >= 0 AND tax_amount = cgst_amount + sgst_amount + igst_amount AND total_amount = taxable_amount + tax_amount");
                    table.CheckConstraint("ck_sales_return_items_condition", "reported_condition IN ('good','damaged','defective','supplier_return')");
                    table.CheckConstraint("ck_sales_return_items_quantity", "quantity > 0");
                    table.ForeignKey(
                        name: "f_k_sales_return_items_invoice_items_tenant_id_shop_id_invoice_~",
                        columns: x => new { x.tenant_id, x.shop_id, x.invoice_id, x.invoice_item_id },
                        principalTable: "invoice_items",
                        principalColumns: new[] { "tenant_id", "shop_id", "invoice_id", "invoice_item_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_sales_return_items_sales_returns_tenant_id_shop_id_invoice_~",
                        columns: x => new { x.tenant_id, x.shop_id, x.invoice_id, x.sales_return_id },
                        principalTable: "sales_returns",
                        principalColumns: new[] { "tenant_id", "shop_id", "invoice_id", "sales_return_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "customer_credit_transactions",
                columns: table => new
                {
                    customer_credit_transaction_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    entry_number = table.Column<long>(type: "bigint", nullable: false),
                    transaction_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    balance_after = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    sales_return_id = table.Column<Guid>(type: "uuid", nullable: true),
                    credit_note_id = table.Column<Guid>(type: "uuid", nullable: true),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: true),
                    payment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    replacement_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    remarks = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_customer_credit_transactions", x => x.customer_credit_transaction_id);
                    table.CheckConstraint("ck_customer_credit_transactions_balance", "balance_after >= 0");
                    table.CheckConstraint("ck_customer_credit_transactions_entry", "entry_number >= 1");
                    table.CheckConstraint("ck_customer_credit_transactions_sign", "(transaction_type = 'credit_applied' AND amount < 0) OR (transaction_type <> 'credit_applied' AND amount > 0)");
                    table.CheckConstraint("ck_customer_credit_transactions_type", "transaction_type IN ('credit_issued','credit_applied','credit_restored')");
                    table.ForeignKey(
                        name: "f_k_customer_credit_transactions_credit_notes_credit_note_id",
                        column: x => x.credit_note_id,
                        principalTable: "credit_notes",
                        principalColumn: "credit_note_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_customer_credit_transactions_customer_shop_mappings_tenant_~",
                        columns: x => new { x.tenant_id, x.customer_id, x.shop_id },
                        principalTable: "customer_shop_mappings",
                        principalColumns: new[] { "tenant_id", "customer_id", "shop_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_customer_credit_transactions_invoices_invoice_id",
                        column: x => x.invoice_id,
                        principalTable: "invoices",
                        principalColumn: "invoice_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_customer_credit_transactions_payments_payment_id",
                        column: x => x.payment_id,
                        principalTable: "payments",
                        principalColumn: "payment_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_customer_credit_transactions_sales_returns_sales_return_id",
                        column: x => x.sales_return_id,
                        principalTable: "sales_returns",
                        principalColumn: "sales_return_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "refund_transactions",
                columns: table => new
                {
                    refund_transaction_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    refund_number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    sales_return_id = table.Column<Guid>(type: "uuid", nullable: false),
                    credit_note_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    original_payment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    payment_method_id = table.Column<Guid>(type: "uuid", nullable: false),
                    method_code_snapshot = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    method_name_snapshot = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    refund_date = table.Column<DateOnly>(type: "date", nullable: false),
                    reference_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    remarks = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_refund_transactions", x => x.refund_transaction_id);
                    table.CheckConstraint("ck_refund_transactions_amount", "amount > 0");
                    table.ForeignKey(
                        name: "f_k_refund_transactions_credit_notes_tenant_id_shop_id_credit_n~",
                        columns: x => new { x.tenant_id, x.shop_id, x.credit_note_id },
                        principalTable: "credit_notes",
                        principalColumns: new[] { "tenant_id", "shop_id", "credit_note_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_refund_transactions_payment_methods_tenant_id_shop_id_payme~",
                        columns: x => new { x.tenant_id, x.shop_id, x.payment_method_id },
                        principalTable: "payment_methods",
                        principalColumns: new[] { "tenant_id", "shop_id", "payment_method_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_refund_transactions_payments_original_payment_id",
                        column: x => x.original_payment_id,
                        principalTable: "payments",
                        principalColumn: "payment_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_refund_transactions_sales_returns_tenant_id_shop_id_invoice~",
                        columns: x => new { x.tenant_id, x.shop_id, x.invoice_id, x.sales_return_id },
                        principalTable: "sales_returns",
                        principalColumns: new[] { "tenant_id", "shop_id", "invoice_id", "sales_return_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "credit_note_items",
                columns: table => new
                {
                    credit_note_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    credit_note_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sales_return_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_number = table.Column<int>(type: "integer", nullable: false),
                    product_name_snapshot = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    sku_code_snapshot = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    unit_name_snapshot = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    hsn_sac_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    taxable_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    gst_rate = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    is_tax_exempt = table.Column<bool>(type: "boolean", nullable: false),
                    cgst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    sgst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    igst_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax_snapshot_json = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_credit_note_items", x => x.credit_note_item_id);
                    table.CheckConstraint("ck_credit_note_items_amounts", "taxable_amount >= 0 AND tax_amount = cgst_amount + sgst_amount + igst_amount AND total_amount = taxable_amount + tax_amount");
                    table.CheckConstraint("ck_credit_note_items_quantity", "quantity > 0");
                    table.ForeignKey(
                        name: "f_k_credit_note_items_credit_notes_tenant_id_shop_id_credit_not~",
                        columns: x => new { x.tenant_id, x.shop_id, x.credit_note_id },
                        principalTable: "credit_notes",
                        principalColumns: new[] { "tenant_id", "shop_id", "credit_note_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_credit_note_items_invoice_items_invoice_item_id",
                        column: x => x.invoice_item_id,
                        principalTable: "invoice_items",
                        principalColumn: "invoice_item_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_credit_note_items_sales_return_items_tenant_id_shop_id_sale~",
                        columns: x => new { x.tenant_id, x.shop_id, x.sales_return_item_id },
                        principalTable: "sales_return_items",
                        principalColumns: new[] { "tenant_id", "shop_id", "sales_return_item_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sales_return_stock_dispositions",
                columns: table => new
                {
                    sales_return_stock_disposition_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sales_return_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sales_return_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    condition = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    restockable = table.Column<bool>(type: "boolean", nullable: false),
                    stock_bucket = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    location = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    recorded_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_sales_return_stock_dispositions", x => x.sales_return_stock_disposition_id);
                    table.CheckConstraint("ck_sales_return_stock_dispositions_bucket", "stock_bucket = CASE condition WHEN 'good' THEN 'sellable' ELSE condition END");
                    table.CheckConstraint("ck_sales_return_stock_dispositions_condition", "condition IN ('good','damaged','defective','supplier_return')");
                    table.CheckConstraint("ck_sales_return_stock_dispositions_quantity", "quantity > 0");
                    table.CheckConstraint("ck_sales_return_stock_dispositions_restockable", "restockable = (condition = 'good')");
                    table.ForeignKey(
                        name: "f_k_sales_return_stock_dispositions_sales_return_items_tenant_i~",
                        columns: x => new { x.tenant_id, x.shop_id, x.sales_return_id, x.sales_return_item_id },
                        principalTable: "sales_return_items",
                        principalColumns: new[] { "tenant_id", "shop_id", "sales_return_id", "sales_return_item_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_sales_return_stock_dispositions_sales_returns_tenant_id_sho~",
                        columns: x => new { x.tenant_id, x.shop_id, x.sales_return_id },
                        principalTable: "sales_returns",
                        principalColumns: new[] { "tenant_id", "shop_id", "sales_return_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "replacement_orders",
                columns: table => new
                {
                    replacement_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sales_return_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_number_snapshot = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    replacement_value = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    applied_return_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    price_difference = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    customer_credit_transaction_id = table.Column<Guid>(type: "uuid", nullable: true),
                    remarks = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_replacement_orders", x => x.replacement_order_id);
                    table.CheckConstraint("ck_replacement_orders_amounts", "replacement_value >= 0 AND applied_return_amount >= 0 AND applied_return_amount <= replacement_value AND price_difference = replacement_value - applied_return_amount");
                    table.ForeignKey(
                        name: "f_k_replacement_orders_customer_credit_transactions_customer_cr~",
                        column: x => x.customer_credit_transaction_id,
                        principalTable: "customer_credit_transactions",
                        principalColumn: "customer_credit_transaction_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_replacement_orders_orders_tenant_id_shop_id_order_id",
                        columns: x => new { x.tenant_id, x.shop_id, x.order_id },
                        principalTable: "orders",
                        principalColumns: new[] { "tenant_id", "shop_id", "order_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_replacement_orders_sales_returns_tenant_id_shop_id_sales_re~",
                        columns: x => new { x.tenant_id, x.shop_id, x.sales_return_id },
                        principalTable: "sales_returns",
                        principalColumns: new[] { "tenant_id", "shop_id", "sales_return_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sales_return_resolutions",
                columns: table => new
                {
                    sales_return_resolution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sales_return_id = table.Column<Guid>(type: "uuid", nullable: false),
                    resolution_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    refund_transaction_id = table.Column<Guid>(type: "uuid", nullable: true),
                    customer_credit_transaction_id = table.Column<Guid>(type: "uuid", nullable: true),
                    replacement_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    remarks = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_sales_return_resolutions", x => x.sales_return_resolution_id);
                    table.CheckConstraint("ck_sales_return_resolutions_amount", "amount > 0");
                    table.CheckConstraint("ck_sales_return_resolutions_link", "(resolution_type = 'refund' AND refund_transaction_id IS NOT NULL) OR (resolution_type = 'customer_credit' AND customer_credit_transaction_id IS NOT NULL) OR (resolution_type = 'replacement' AND replacement_order_id IS NOT NULL)");
                    table.CheckConstraint("ck_sales_return_resolutions_type", "resolution_type IN ('refund','customer_credit','replacement')");
                    table.ForeignKey(
                        name: "f_k_sales_return_resolutions_customer_credit_transactions_custo~",
                        column: x => x.customer_credit_transaction_id,
                        principalTable: "customer_credit_transactions",
                        principalColumn: "customer_credit_transaction_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_sales_return_resolutions_refund_transactions_refund_transac~",
                        column: x => x.refund_transaction_id,
                        principalTable: "refund_transactions",
                        principalColumn: "refund_transaction_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_sales_return_resolutions_replacement_orders_replacement_ord~",
                        column: x => x.replacement_order_id,
                        principalTable: "replacement_orders",
                        principalColumn: "replacement_order_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_sales_return_resolutions_sales_returns_tenant_id_shop_id_sa~",
                        columns: x => new { x.tenant_id, x.shop_id, x.sales_return_id },
                        principalTable: "sales_returns",
                        principalColumns: new[] { "tenant_id", "shop_id", "sales_return_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "permissions",
                columns: new[] { "permission_id", "created_at", "permission_code", "permission_name" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-000000000157"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "returns.view", "returns view" },
                    { new Guid("00000000-0000-0000-0000-000000000158"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "returns.create", "returns create" },
                    { new Guid("00000000-0000-0000-0000-000000000159"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "returns.resolve", "returns resolve" },
                    { new Guid("00000000-0000-0000-0000-000000000160"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "customer_credit.view", "customer_credit view" },
                    { new Guid("00000000-0000-0000-0000-000000000161"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "customer_credit.apply", "customer_credit apply" }
                });

            migrationBuilder.InsertData(
                table: "role_permissions",
                columns: new[] { "role_permission_id", "permission_id", "role_id" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-000000001056"), new Guid("00000000-0000-0000-0000-000000000157"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001057"), new Guid("00000000-0000-0000-0000-000000000158"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001058"), new Guid("00000000-0000-0000-0000-000000000159"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001059"), new Guid("00000000-0000-0000-0000-000000000160"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001060"), new Guid("00000000-0000-0000-0000-000000000161"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001156"), new Guid("00000000-0000-0000-0000-000000000157"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001157"), new Guid("00000000-0000-0000-0000-000000000158"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001158"), new Guid("00000000-0000-0000-0000-000000000159"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001159"), new Guid("00000000-0000-0000-0000-000000000160"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001160"), new Guid("00000000-0000-0000-0000-000000000161"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001256"), new Guid("00000000-0000-0000-0000-000000000157"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001257"), new Guid("00000000-0000-0000-0000-000000000158"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001258"), new Guid("00000000-0000-0000-0000-000000000159"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001259"), new Guid("00000000-0000-0000-0000-000000000160"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001260"), new Guid("00000000-0000-0000-0000-000000000161"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001356"), new Guid("00000000-0000-0000-0000-000000000157"), new Guid("00000000-0000-0000-0000-000000000004") },
                    { new Guid("00000000-0000-0000-0000-000000001357"), new Guid("00000000-0000-0000-0000-000000000158"), new Guid("00000000-0000-0000-0000-000000000004") },
                    { new Guid("00000000-0000-0000-0000-000000001359"), new Guid("00000000-0000-0000-0000-000000000160"), new Guid("00000000-0000-0000-0000-000000000004") },
                    { new Guid("00000000-0000-0000-0000-000000001360"), new Guid("00000000-0000-0000-0000-000000000161"), new Guid("00000000-0000-0000-0000-000000000004") },
                    { new Guid("00000000-0000-0000-0000-000000001456"), new Guid("00000000-0000-0000-0000-000000000157"), new Guid("00000000-0000-0000-0000-000000000005") },
                    { new Guid("00000000-0000-0000-0000-000000001457"), new Guid("00000000-0000-0000-0000-000000000158"), new Guid("00000000-0000-0000-0000-000000000005") }
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_document_number_sequences_type",
                table: "document_number_sequences",
                sql: "document_type IN ('invoice','payment','sales_return','credit_note','refund')");

            migrationBuilder.CreateIndex(
                name: "i_x_credit_note_items_invoice_item_id",
                table: "credit_note_items",
                column: "invoice_item_id");

            migrationBuilder.CreateIndex(
                name: "i_x_credit_note_items_tenant_id_shop_id_credit_note_id",
                table: "credit_note_items",
                columns: new[] { "tenant_id", "shop_id", "credit_note_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_credit_note_items_tenant_id_shop_id_sales_return_item_id",
                table: "credit_note_items",
                columns: new[] { "tenant_id", "shop_id", "sales_return_item_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_credit_notes_tenant_id_shop_id_invoice_id",
                table: "credit_notes",
                columns: new[] { "tenant_id", "shop_id", "invoice_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_credit_notes_tenant_id_shop_id_invoice_id_sales_return_id",
                table: "credit_notes",
                columns: new[] { "tenant_id", "shop_id", "invoice_id", "sales_return_id" });

            migrationBuilder.CreateIndex(
                name: "ux_credit_notes_one_per_return",
                table: "credit_notes",
                column: "sales_return_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_credit_notes_shop_number",
                table: "credit_notes",
                columns: new[] { "tenant_id", "shop_id", "credit_note_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "i_x_customer_credit_transactions_credit_note_id",
                table: "customer_credit_transactions",
                column: "credit_note_id");

            migrationBuilder.CreateIndex(
                name: "i_x_customer_credit_transactions_invoice_id",
                table: "customer_credit_transactions",
                column: "invoice_id");

            migrationBuilder.CreateIndex(
                name: "i_x_customer_credit_transactions_payment_id",
                table: "customer_credit_transactions",
                column: "payment_id");

            migrationBuilder.CreateIndex(
                name: "i_x_customer_credit_transactions_sales_return_id",
                table: "customer_credit_transactions",
                column: "sales_return_id");

            migrationBuilder.CreateIndex(
                name: "i_x_customer_credit_transactions_tenant_id_customer_id_shop_id",
                table: "customer_credit_transactions",
                columns: new[] { "tenant_id", "customer_id", "shop_id" });

            migrationBuilder.CreateIndex(
                name: "ux_customer_credit_transactions_entry",
                table: "customer_credit_transactions",
                columns: new[] { "tenant_id", "shop_id", "customer_id", "entry_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "i_x_refund_transactions_original_payment_id",
                table: "refund_transactions",
                column: "original_payment_id");

            migrationBuilder.CreateIndex(
                name: "i_x_refund_transactions_tenant_id_shop_id_credit_note_id",
                table: "refund_transactions",
                columns: new[] { "tenant_id", "shop_id", "credit_note_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_refund_transactions_tenant_id_shop_id_invoice_id",
                table: "refund_transactions",
                columns: new[] { "tenant_id", "shop_id", "invoice_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_refund_transactions_tenant_id_shop_id_invoice_id_sales_retu~",
                table: "refund_transactions",
                columns: new[] { "tenant_id", "shop_id", "invoice_id", "sales_return_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_refund_transactions_tenant_id_shop_id_payment_method_id",
                table: "refund_transactions",
                columns: new[] { "tenant_id", "shop_id", "payment_method_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_refund_transactions_tenant_id_shop_id_sales_return_id",
                table: "refund_transactions",
                columns: new[] { "tenant_id", "shop_id", "sales_return_id" });

            migrationBuilder.CreateIndex(
                name: "ux_refund_transactions_shop_number",
                table: "refund_transactions",
                columns: new[] { "tenant_id", "shop_id", "refund_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "i_x_replacement_orders_customer_credit_transaction_id",
                table: "replacement_orders",
                column: "customer_credit_transaction_id");

            migrationBuilder.CreateIndex(
                name: "i_x_replacement_orders_tenant_id_shop_id_order_id",
                table: "replacement_orders",
                columns: new[] { "tenant_id", "shop_id", "order_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_replacement_orders_tenant_id_shop_id_sales_return_id",
                table: "replacement_orders",
                columns: new[] { "tenant_id", "shop_id", "sales_return_id" });

            migrationBuilder.CreateIndex(
                name: "ux_replacement_orders_order",
                table: "replacement_orders",
                column: "order_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "i_x_sales_return_approvals_tenant_id_shop_id_sales_return_id_ac~",
                table: "sales_return_approvals",
                columns: new[] { "tenant_id", "shop_id", "sales_return_id", "acted_at" });

            migrationBuilder.CreateIndex(
                name: "i_x_sales_return_attachments_tenant_id_shop_id_sales_return_id",
                table: "sales_return_attachments",
                columns: new[] { "tenant_id", "shop_id", "sales_return_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_sales_return_items_tenant_id_shop_id_invoice_id_invoice_ite~",
                table: "sales_return_items",
                columns: new[] { "tenant_id", "shop_id", "invoice_id", "invoice_item_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_sales_return_items_tenant_id_shop_id_invoice_id_sales_retur~",
                table: "sales_return_items",
                columns: new[] { "tenant_id", "shop_id", "invoice_id", "sales_return_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_sales_return_items_tenant_id_shop_id_invoice_item_id",
                table: "sales_return_items",
                columns: new[] { "tenant_id", "shop_id", "invoice_item_id" });

            migrationBuilder.CreateIndex(
                name: "ux_sales_return_items_line_once",
                table: "sales_return_items",
                columns: new[] { "sales_return_id", "invoice_item_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "i_x_sales_return_resolutions_customer_credit_transaction_id",
                table: "sales_return_resolutions",
                column: "customer_credit_transaction_id");

            migrationBuilder.CreateIndex(
                name: "i_x_sales_return_resolutions_refund_transaction_id",
                table: "sales_return_resolutions",
                column: "refund_transaction_id");

            migrationBuilder.CreateIndex(
                name: "i_x_sales_return_resolutions_replacement_order_id",
                table: "sales_return_resolutions",
                column: "replacement_order_id");

            migrationBuilder.CreateIndex(
                name: "i_x_sales_return_resolutions_tenant_id_shop_id_sales_return_id",
                table: "sales_return_resolutions",
                columns: new[] { "tenant_id", "shop_id", "sales_return_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_sales_return_stock_dispositions_tenant_id_shop_id_sales_ret~",
                table: "sales_return_stock_dispositions",
                columns: new[] { "tenant_id", "shop_id", "sales_return_id", "sales_return_item_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_sales_returns_tenant_id_shop_id_customer_id_invoice_id",
                table: "sales_returns",
                columns: new[] { "tenant_id", "shop_id", "customer_id", "invoice_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_sales_returns_tenant_id_shop_id_customer_id_return_date",
                table: "sales_returns",
                columns: new[] { "tenant_id", "shop_id", "customer_id", "return_date" });

            migrationBuilder.CreateIndex(
                name: "i_x_sales_returns_tenant_id_shop_id_order_id_invoice_id",
                table: "sales_returns",
                columns: new[] { "tenant_id", "shop_id", "order_id", "invoice_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_sales_returns_tenant_id_shop_id_status_return_date",
                table: "sales_returns",
                columns: new[] { "tenant_id", "shop_id", "status", "return_date" });

            migrationBuilder.CreateIndex(
                name: "ux_sales_returns_shop_return_number",
                table: "sales_returns",
                columns: new[] { "tenant_id", "shop_id", "return_number" },
                unique: true);
            // Returns, credit notes, refunds, replacements and the credit ledger are financial records: history rows are
            // append-only, documents are never deleted, and terminal returns are frozen.
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_sales_return_approvals_append_only BEFORE UPDATE OR DELETE ON sales_return_approvals
                    FOR EACH ROW EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_sales_return_attachments_append_only BEFORE UPDATE OR DELETE ON sales_return_attachments
                    FOR EACH ROW EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_sales_return_resolutions_append_only BEFORE UPDATE OR DELETE ON sales_return_resolutions
                    FOR EACH ROW EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_sales_return_stock_dispositions_append_only BEFORE UPDATE OR DELETE ON sales_return_stock_dispositions
                    FOR EACH ROW EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_credit_note_items_append_only BEFORE UPDATE OR DELETE ON credit_note_items
                    FOR EACH ROW EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_customer_credit_transactions_append_only BEFORE UPDATE OR DELETE ON customer_credit_transactions
                    FOR EACH ROW EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_refund_transactions_append_only BEFORE UPDATE OR DELETE ON refund_transactions
                    FOR EACH ROW EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_replacement_orders_append_only BEFORE UPDATE OR DELETE ON replacement_orders
                    FOR EACH ROW EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_sales_returns_no_delete BEFORE DELETE ON sales_returns
                    FOR EACH ROW EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_credit_notes_no_delete BEFORE DELETE ON credit_notes
                    FOR EACH ROW EXECUTE FUNCTION billing_reject_change();

                CREATE TRIGGER trg_sales_returns_no_truncate BEFORE TRUNCATE ON sales_returns
                    FOR EACH STATEMENT EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_sales_return_items_no_truncate BEFORE TRUNCATE ON sales_return_items
                    FOR EACH STATEMENT EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_sales_return_approvals_no_truncate BEFORE TRUNCATE ON sales_return_approvals
                    FOR EACH STATEMENT EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_sales_return_attachments_no_truncate BEFORE TRUNCATE ON sales_return_attachments
                    FOR EACH STATEMENT EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_sales_return_resolutions_no_truncate BEFORE TRUNCATE ON sales_return_resolutions
                    FOR EACH STATEMENT EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_sales_return_stock_dispositions_no_truncate BEFORE TRUNCATE ON sales_return_stock_dispositions
                    FOR EACH STATEMENT EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_credit_notes_no_truncate BEFORE TRUNCATE ON credit_notes
                    FOR EACH STATEMENT EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_credit_note_items_no_truncate BEFORE TRUNCATE ON credit_note_items
                    FOR EACH STATEMENT EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_customer_credit_transactions_no_truncate BEFORE TRUNCATE ON customer_credit_transactions
                    FOR EACH STATEMENT EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_refund_transactions_no_truncate BEFORE TRUNCATE ON refund_transactions
                    FOR EACH STATEMENT EXECUTE FUNCTION billing_reject_change();
                CREATE TRIGGER trg_replacement_orders_no_truncate BEFORE TRUNCATE ON replacement_orders
                    FOR EACH STATEMENT EXECUTE FUNCTION billing_reject_change();

                -- Workflow guard: only valid status moves; amounts are fixed once the return leaves draft; the resolved
                -- amount only grows; rejected, cancelled and completed returns never change again.
                CREATE FUNCTION sales_returns_protect() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF OLD.status IN ('completed', 'rejected', 'cancelled') THEN
                        RAISE EXCEPTION 'sales_return_locked: return % is %', OLD.return_number, OLD.status;
                    END IF;
                    IF NEW.status <> OLD.status AND NOT (
                        (OLD.status = 'draft' AND NEW.status IN ('pending_approval', 'cancelled'))
                        OR (OLD.status = 'pending_approval' AND NEW.status IN ('approved', 'rejected', 'cancelled'))
                        OR (OLD.status = 'approved' AND NEW.status IN ('completed', 'cancelled'))) THEN
                        RAISE EXCEPTION 'sales_return_locked: % to % is not allowed', OLD.status, NEW.status;
                    END IF;
                    IF OLD.status <> 'draft' AND (NEW.taxable_amount, NEW.cgst_amount, NEW.sgst_amount, NEW.igst_amount, NEW.total_amount,
                            NEW.invoice_id, NEW.customer_id, NEW.return_number, NEW.return_date)
                        IS DISTINCT FROM (OLD.taxable_amount, OLD.cgst_amount, OLD.sgst_amount, OLD.igst_amount, OLD.total_amount,
                            OLD.invoice_id, OLD.customer_id, OLD.return_number, OLD.return_date) THEN
                        RAISE EXCEPTION 'sales_return_locked: values of return % are fixed after submission', OLD.return_number;
                    END IF;
                    IF NEW.resolved_amount < OLD.resolved_amount THEN
                        RAISE EXCEPTION 'sales_return_locked: resolved amount cannot decrease';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER trg_sales_returns_protect BEFORE UPDATE ON sales_returns
                    FOR EACH ROW EXECUTE FUNCTION sales_returns_protect();

                -- Return lines change only while the return is a draft (edits replace them), and an insert may never take
                -- an invoice line past its invoiced quantity across all active returns. The invoice row is locked so
                -- concurrent returns are checked one after the other.
                CREATE FUNCTION sales_return_items_guard() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE
                    parent_status text;
                    invoiced numeric;
                    returned numeric;
                BEGIN
                    IF TG_OP = 'UPDATE' THEN
                        RAISE EXCEPTION 'sales_return_locked: return lines are replaced, not updated';
                    END IF;
                    SELECT status INTO parent_status FROM sales_returns
                    WHERE sales_return_id = CASE WHEN TG_OP = 'DELETE' THEN OLD.sales_return_id ELSE NEW.sales_return_id END;
                    IF parent_status IS DISTINCT FROM 'draft' THEN
                        RAISE EXCEPTION 'sales_return_locked: lines can change only on a draft return';
                    END IF;
                    IF TG_OP = 'DELETE' THEN
                        RETURN OLD;
                    END IF;
                    SELECT ii.quantity INTO invoiced
                    FROM invoice_items ii JOIN invoices i ON i.invoice_id = ii.invoice_id
                    WHERE ii.invoice_item_id = NEW.invoice_item_id AND i.status = 'issued'
                    FOR UPDATE OF i;
                    IF invoiced IS NULL THEN
                        RAISE EXCEPTION 'return_quantity_exceeded: invoice line % is not on an issued invoice', NEW.invoice_item_id;
                    END IF;
                    SELECT coalesce(sum(sri.quantity), 0) INTO returned
                    FROM sales_return_items sri JOIN sales_returns sr ON sr.sales_return_id = sri.sales_return_id
                    WHERE sri.invoice_item_id = NEW.invoice_item_id
                      AND sr.status IN ('draft', 'pending_approval', 'approved', 'completed');
                    IF returned + NEW.quantity > invoiced THEN
                        RAISE EXCEPTION 'return_quantity_exceeded: invoice line %', NEW.invoice_item_id;
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER trg_sales_return_items_guard BEFORE INSERT OR UPDATE OR DELETE ON sales_return_items
                    FOR EACH ROW EXECUTE FUNCTION sales_return_items_guard();

                -- Credit notes are fixed once issued; only the cached PDF reference may be updated.
                CREATE FUNCTION credit_notes_protect() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF (to_jsonb(NEW) - 'pdf_storage_key' - 'pdf_document_version' - 'pdf_generated_at')
                        <> (to_jsonb(OLD) - 'pdf_storage_key' - 'pdf_document_version' - 'pdf_generated_at') THEN
                        RAISE EXCEPTION 'credit note % cannot be changed after issue', OLD.credit_note_number
                            USING ERRCODE = 'restrict_violation';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER trg_credit_notes_protect BEFORE UPDATE ON credit_notes
                    FOR EACH ROW EXECUTE FUNCTION credit_notes_protect();

                -- Each ledger entry continues the customer's previous entry in the shop: next entry number, running balance
                -- equal to the previous balance plus the amount, never below zero.
                CREATE FUNCTION customer_credit_transactions_continuity() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE
                    last_entry bigint;
                    last_balance numeric;
                BEGIN
                    SELECT entry_number, balance_after INTO last_entry, last_balance
                    FROM customer_credit_transactions
                    WHERE tenant_id = NEW.tenant_id AND shop_id = NEW.shop_id AND customer_id = NEW.customer_id
                    ORDER BY entry_number DESC LIMIT 1;
                    IF NEW.entry_number <> coalesce(last_entry, 0) + 1
                        OR NEW.balance_after <> coalesce(last_balance, 0) + NEW.amount
                        OR NEW.balance_after < 0 THEN
                        RAISE EXCEPTION 'customer_credit_ledger: entry % does not continue the ledger of customer %', NEW.entry_number, NEW.customer_id;
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER trg_customer_credit_transactions_continuity BEFORE INSERT ON customer_credit_transactions
                    FOR EACH ROW EXECUTE FUNCTION customer_credit_transactions_continuity();
                """);

            migrationBuilder.Sql("""
                ALTER TABLE sales_returns ENABLE ROW LEVEL SECURITY;
                ALTER TABLE sales_returns FORCE ROW LEVEL SECURITY;
                CREATE POLICY sales_returns_isolation ON sales_returns
                    USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE sales_return_items ENABLE ROW LEVEL SECURITY;
                ALTER TABLE sales_return_items FORCE ROW LEVEL SECURITY;
                CREATE POLICY sales_return_items_isolation ON sales_return_items
                    USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE credit_notes ENABLE ROW LEVEL SECURITY;
                ALTER TABLE credit_notes FORCE ROW LEVEL SECURITY;
                CREATE POLICY credit_notes_isolation ON credit_notes
                    USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE sales_return_approvals ENABLE ROW LEVEL SECURITY;
                ALTER TABLE sales_return_approvals FORCE ROW LEVEL SECURITY;
                CREATE POLICY sales_return_approvals_read ON sales_return_approvals FOR SELECT USING (tenant_id = current_tenant_id());
                CREATE POLICY sales_return_approvals_append ON sales_return_approvals FOR INSERT WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE sales_return_attachments ENABLE ROW LEVEL SECURITY;
                ALTER TABLE sales_return_attachments FORCE ROW LEVEL SECURITY;
                CREATE POLICY sales_return_attachments_read ON sales_return_attachments FOR SELECT USING (tenant_id = current_tenant_id());
                CREATE POLICY sales_return_attachments_append ON sales_return_attachments FOR INSERT WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE sales_return_resolutions ENABLE ROW LEVEL SECURITY;
                ALTER TABLE sales_return_resolutions FORCE ROW LEVEL SECURITY;
                CREATE POLICY sales_return_resolutions_read ON sales_return_resolutions FOR SELECT USING (tenant_id = current_tenant_id());
                CREATE POLICY sales_return_resolutions_append ON sales_return_resolutions FOR INSERT WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE sales_return_stock_dispositions ENABLE ROW LEVEL SECURITY;
                ALTER TABLE sales_return_stock_dispositions FORCE ROW LEVEL SECURITY;
                CREATE POLICY sales_return_stock_dispositions_read ON sales_return_stock_dispositions FOR SELECT USING (tenant_id = current_tenant_id());
                CREATE POLICY sales_return_stock_dispositions_append ON sales_return_stock_dispositions FOR INSERT WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE credit_note_items ENABLE ROW LEVEL SECURITY;
                ALTER TABLE credit_note_items FORCE ROW LEVEL SECURITY;
                CREATE POLICY credit_note_items_read ON credit_note_items FOR SELECT USING (tenant_id = current_tenant_id());
                CREATE POLICY credit_note_items_append ON credit_note_items FOR INSERT WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE customer_credit_transactions ENABLE ROW LEVEL SECURITY;
                ALTER TABLE customer_credit_transactions FORCE ROW LEVEL SECURITY;
                CREATE POLICY customer_credit_transactions_read ON customer_credit_transactions FOR SELECT USING (tenant_id = current_tenant_id());
                CREATE POLICY customer_credit_transactions_append ON customer_credit_transactions FOR INSERT WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE refund_transactions ENABLE ROW LEVEL SECURITY;
                ALTER TABLE refund_transactions FORCE ROW LEVEL SECURITY;
                CREATE POLICY refund_transactions_read ON refund_transactions FOR SELECT USING (tenant_id = current_tenant_id());
                CREATE POLICY refund_transactions_append ON refund_transactions FOR INSERT WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE replacement_orders ENABLE ROW LEVEL SECURITY;
                ALTER TABLE replacement_orders FORCE ROW LEVEL SECURITY;
                CREATE POLICY replacement_orders_read ON replacement_orders FOR SELECT USING (tenant_id = current_tenant_id());
                CREATE POLICY replacement_orders_append ON replacement_orders FOR INSERT WITH CHECK (tenant_id = current_tenant_id());
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION IF EXISTS customer_credit_transactions_continuity() CASCADE;
                DROP FUNCTION IF EXISTS credit_notes_protect() CASCADE;
                DROP FUNCTION IF EXISTS sales_return_items_guard() CASCADE;
                DROP FUNCTION IF EXISTS sales_returns_protect() CASCADE;
                """);

            migrationBuilder.DropTable(
                name: "credit_note_items");

            migrationBuilder.DropTable(
                name: "sales_return_approvals");

            migrationBuilder.DropTable(
                name: "sales_return_attachments");

            migrationBuilder.DropTable(
                name: "sales_return_resolutions");

            migrationBuilder.DropTable(
                name: "sales_return_stock_dispositions");

            migrationBuilder.DropTable(
                name: "refund_transactions");

            migrationBuilder.DropTable(
                name: "replacement_orders");

            migrationBuilder.DropTable(
                name: "sales_return_items");

            migrationBuilder.DropTable(
                name: "customer_credit_transactions");

            migrationBuilder.DropTable(
                name: "credit_notes");

            migrationBuilder.DropTable(
                name: "sales_returns");

            migrationBuilder.DropUniqueConstraint(
                name: "a_k_invoice_items_tenant_id_shop_id_invoice_id_invoice_item_id",
                table: "invoice_items");

            migrationBuilder.DropCheckConstraint(
                name: "ck_document_number_sequences_type",
                table: "document_number_sequences");

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001056"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001057"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001058"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001059"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001060"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001156"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001157"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001158"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001159"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001160"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001256"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001257"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001258"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001259"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001260"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001356"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001357"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001359"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001360"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001456"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001457"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000157"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000158"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000159"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000160"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000161"));

            migrationBuilder.AddCheckConstraint(
                name: "ck_document_number_sequences_type",
                table: "document_number_sequences",
                sql: "document_type IN ('invoice','payment')");
        }
    }
}
