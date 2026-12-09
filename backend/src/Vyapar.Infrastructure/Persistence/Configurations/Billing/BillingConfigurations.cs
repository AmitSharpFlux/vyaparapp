using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vyapar.Domain.Entities.Billing;
using Vyapar.Domain.Entities.Customers;
using Vyapar.Domain.Entities.Orders;
using Vyapar.Domain.Entities.Shops;

namespace Vyapar.Infrastructure.Persistence.Configurations.Billing;

// Financial records are never deleted: every foreign key restricts deletes, and the migration adds triggers
// that reject DELETE/TRUNCATE on all billing tables, freeze issued invoice amounts and snapshots, make
// items, adjustments, history, allocations and numbering audit append-only, and refuse invoice lines that
// would bill more than the ordered or fulfilled quantity.

public sealed class InvoiceNumberSettingConfiguration : IEntityTypeConfiguration<InvoiceNumberSetting>
{
    public void Configure(EntityTypeBuilder<InvoiceNumberSetting> builder)
    {
        builder.ToTable("invoice_number_settings", t =>
        {
            t.HasCheckConstraint("ck_invoice_number_settings_suffix_mode",
                "suffix_mode IN ('none','fy_start_yy','fy_end_yy','fy_full','custom')");
            t.HasCheckConstraint("ck_invoice_number_settings_custom_suffix",
                "suffix_mode <> 'custom' OR (custom_suffix IS NOT NULL AND length(custom_suffix) > 0)");
            t.HasCheckConstraint("ck_invoice_number_settings_digits", "minimum_digits BETWEEN 0 AND 10");
            t.HasCheckConstraint("ck_invoice_number_settings_month", "financial_year_start_month BETWEEN 1 AND 12");
            t.HasCheckConstraint("ck_invoice_number_settings_starting_number", "starting_number >= 1");
            t.HasCheckConstraint("ck_invoice_number_settings_reset_suffix",
                "NOT reset_every_financial_year OR suffix_mode IN ('fy_start_yy','fy_end_yy','fy_full')");
        });
        builder.HasKey(x => new { x.TenantId, x.ShopId });
        builder.Property(x => x.Prefix).HasMaxLength(20).IsRequired();
        builder.Property(x => x.SuffixMode).HasMaxLength(20).IsRequired();
        builder.Property(x => x.CustomSuffix).HasMaxLength(20);
        builder.Property(x => x.SuffixSeparator).HasMaxLength(3).IsRequired();
        builder.HasOne<Shop>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class DocumentNumberSequenceConfiguration : IEntityTypeConfiguration<DocumentNumberSequence>
{
    public void Configure(EntityTypeBuilder<DocumentNumberSequence> builder)
    {
        builder.ToTable("document_number_sequences", t =>
        {
            t.HasCheckConstraint("ck_document_number_sequences_type", "document_type IN ('invoice','payment','sales_return','credit_note','refund','inventory_adjustment','warehouse_transfer')");
            t.HasCheckConstraint("ck_document_number_sequences_last_value", "last_value >= 0");
        });
        builder.HasKey(x => new { x.TenantId, x.ShopId, x.DocumentType, x.PeriodKey });
        builder.Property(x => x.DocumentType).HasMaxLength(20);
        builder.Property(x => x.PeriodKey).HasMaxLength(20);
        builder.HasOne<Shop>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class InvoiceNumberingAuditConfiguration : IEntityTypeConfiguration<InvoiceNumberingAudit>
{
    public void Configure(EntityTypeBuilder<InvoiceNumberingAudit> builder)
    {
        builder.ToTable("invoice_numbering_audit", t =>
            t.HasCheckConstraint("ck_invoice_numbering_audit_action", "action IN ('settings_updated','sequence_reset')"));
        builder.HasKey(x => x.InvoiceNumberingAuditId);
        builder.Property(x => x.InvoiceNumberingAuditId).ValueGeneratedNever();
        builder.Property(x => x.Action).HasMaxLength(30).IsRequired();
        builder.Property(x => x.PeriodKey).HasMaxLength(20);
        builder.Property(x => x.PreviousValuesJson).HasColumnType("jsonb");
        builder.Property(x => x.NewValuesJson).HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        builder.HasOne<Shop>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.ChangedAt });
    }
}

public sealed class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> builder)
    {
        builder.ToTable("invoices", t =>
        {
            t.HasCheckConstraint("ck_invoices_status", "status IN ('issued','cancelled')");
            t.HasCheckConstraint("ck_invoices_payment_status", "payment_status IN ('unpaid','partially_paid','paid','cancelled')");
            t.HasCheckConstraint("ck_invoices_type", "invoice_type IN ('full_order','fulfillment')");
            t.HasCheckConstraint("ck_invoices_sequence_number", "sequence_number >= 1");
            t.HasCheckConstraint("ck_invoices_dates", "due_date >= invoice_date");
            t.HasCheckConstraint("ck_invoices_terms", "payment_terms_days BETWEEN 0 AND 365");
            t.HasCheckConstraint("ck_invoices_amounts",
                "subtotal >= 0 AND discount_amount >= 0 AND taxable_amount >= 0 AND cgst_amount >= 0 AND sgst_amount >= 0 "
                + "AND igst_amount >= 0 AND tax_amount = cgst_amount + sgst_amount + igst_amount AND grand_total >= 0");
            t.HasCheckConstraint("ck_invoices_paid",
                "amount_paid >= 0 AND amount_paid <= grand_total "
                + "AND outstanding_amount = CASE WHEN status = 'cancelled' THEN 0 ELSE grand_total - amount_paid END");
            t.HasCheckConstraint("ck_invoices_cancellation",
                "(status = 'cancelled') = (cancelled_at IS NOT NULL AND cancelled_by_user_id IS NOT NULL AND cancellation_reason IS NOT NULL)");
            t.HasCheckConstraint("ck_invoices_cancelled_unpaid",
                "status <> 'cancelled' OR (amount_paid = 0 AND payment_status = 'cancelled')");
            t.HasCheckConstraint("ck_invoices_document_version", "document_version >= 1");
        });
        builder.HasKey(x => x.InvoiceId);
        builder.HasAlternateKey(x => new { x.TenantId, x.ShopId, x.InvoiceId });
        builder.HasAlternateKey(x => new { x.TenantId, x.ShopId, x.OrderId, x.InvoiceId });
        builder.HasAlternateKey(x => new { x.TenantId, x.ShopId, x.CustomerId, x.InvoiceId });
        builder.Property(x => x.InvoiceId).ValueGeneratedNever();
        builder.Property(x => x.InvoiceNumber).HasMaxLength(60).IsRequired();
        builder.Property(x => x.SequenceKey).HasMaxLength(20).IsRequired();
        builder.Property(x => x.FinancialYear).HasMaxLength(20).IsRequired();
        builder.Property(x => x.InvoiceType).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.PaymentStatus).HasMaxLength(20).IsRequired();
        builder.Property(x => x.PaymentTerms).HasMaxLength(200);
        builder.Property(x => x.CurrencyCode).HasMaxLength(3).IsFixedLength().IsRequired();
        builder.Property(x => x.PlaceOfSupplyState).HasMaxLength(100);
        builder.Property(x => x.OrderNumberSnapshot).HasMaxLength(40).IsRequired();
        builder.Property(x => x.CustomerNameSnapshot).HasMaxLength(200).IsRequired();
        builder.Property(x => x.ShopSnapshotJson).HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.CustomerSnapshotJson).HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.DeliveryAddressSnapshot).HasColumnType("jsonb");
        foreach (var amount in new[] { nameof(Invoice.Subtotal), nameof(Invoice.DiscountAmount), nameof(Invoice.TaxableAmount),
                     nameof(Invoice.CgstAmount), nameof(Invoice.SgstAmount), nameof(Invoice.IgstAmount), nameof(Invoice.TaxAmount),
                     nameof(Invoice.AdjustmentAmount), nameof(Invoice.GrandTotal), nameof(Invoice.AmountPaid), nameof(Invoice.OutstandingAmount) })
            builder.Property<decimal>(amount).HasPrecision(18, 2);
        builder.Property(x => x.Notes).HasMaxLength(2000);
        builder.Property(x => x.TermsAndConditions).HasMaxLength(2000);
        builder.Property(x => x.FooterText).HasMaxLength(500);
        builder.Property(x => x.PaymentInstructions).HasMaxLength(1000);
        builder.Property(x => x.PdfStorageKey).HasMaxLength(500);
        builder.Property(x => x.CancellationReason).HasMaxLength(1000);
        builder.HasOne<Shop>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Order>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.OrderId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.OrderId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CustomerShopMapping>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.CustomerId, x.ShopId })
            .HasPrincipalKey(x => new { x.TenantId, x.CustomerId, x.ShopId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.InvoiceNumber }).IsUnique()
            .HasDatabaseName("ux_invoices_shop_invoice_number");
        // A normal order can have only one issued full-order invoice.
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.OrderId }).IsUnique()
            .HasFilter("invoice_type = 'full_order' AND status = 'issued'")
            .HasDatabaseName("ux_invoices_one_issued_full_order");
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.InvoiceDate });
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.CustomerId, x.InvoiceDate });
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.PaymentStatus, x.DueDate });
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.SequenceKey, x.SequenceNumber });
    }
}

public sealed class InvoiceItemConfiguration : IEntityTypeConfiguration<InvoiceItem>
{
    public void Configure(EntityTypeBuilder<InvoiceItem> builder)
    {
        builder.ToTable("invoice_items", t =>
        {
            t.HasCheckConstraint("ck_invoice_items_quantity", "quantity > 0");
            t.HasCheckConstraint("ck_invoice_items_line_number", "line_number > 0");
            t.HasCheckConstraint("ck_invoice_items_amounts",
                "base_unit_price >= 0 AND unit_price >= 0 AND discount_amount >= 0 AND taxable_amount >= 0 AND cgst_amount >= 0 "
                + "AND sgst_amount >= 0 AND igst_amount >= 0 AND tax_amount = cgst_amount + sgst_amount + igst_amount AND final_line_amount >= 0");
            t.HasCheckConstraint("ck_invoice_items_rate", "gst_rate BETWEEN 0 AND 100");
            t.HasCheckConstraint("ck_invoice_items_price_mode", "price_mode IN ('inclusive','exclusive')");
            t.HasCheckConstraint("ck_invoice_items_fulfillment",
                "(order_fulfillment_id IS NULL) = (order_fulfillment_item_id IS NULL)");
        });
        builder.HasKey(x => x.InvoiceItemId);
        builder.Property(x => x.InvoiceItemId).ValueGeneratedNever();
        builder.Property(x => x.ProductNameSnapshot).HasMaxLength(200).IsRequired();
        builder.Property(x => x.SkuCodeSnapshot).HasMaxLength(100).IsRequired();
        builder.Property(x => x.VariantSnapshot).HasMaxLength(300);
        builder.Property(x => x.PackagingSnapshot).HasMaxLength(300);
        builder.Property(x => x.UnitNameSnapshot).HasMaxLength(50).IsRequired();
        builder.Property(x => x.HsnSacCode).HasMaxLength(8);
        builder.Property(x => x.PriceMode).HasMaxLength(10).IsRequired();
        builder.Property(x => x.Quantity).HasPrecision(18, 4);
        builder.Property(x => x.GstRate).HasPrecision(5, 2);
        foreach (var amount in new[] { nameof(InvoiceItem.BaseUnitPrice), nameof(InvoiceItem.UnitPrice), nameof(InvoiceItem.DiscountAmount),
                     nameof(InvoiceItem.TaxableAmount), nameof(InvoiceItem.CgstAmount), nameof(InvoiceItem.SgstAmount),
                     nameof(InvoiceItem.IgstAmount), nameof(InvoiceItem.TaxAmount), nameof(InvoiceItem.FinalLineAmount) })
            builder.Property<decimal>(amount).HasPrecision(18, 2);
        builder.Property(x => x.PriceSnapshotJson).HasColumnType("jsonb");
        builder.Property(x => x.TaxSnapshotJson).HasColumnType("jsonb");
        // Items reference the invoice through (tenant, shop, order, invoice): a line can only bill its invoice's own order.
        builder.HasOne(x => x.Invoice).WithMany(x => x.Items)
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.OrderId, x.InvoiceId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.OrderId, x.InvoiceId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<OrderItem>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.OrderId, x.OrderItemId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.OrderId, x.OrderItemId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<OrderFulfillment>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.OrderId, x.OrderFulfillmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.OrderId, x.OrderFulfillmentId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<OrderFulfillmentItem>().WithMany()
            .HasForeignKey(x => x.OrderFulfillmentItemId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.InvoiceId, x.LineNumber }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.OrderId, x.OrderItemId });
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.ProductSkuId });
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.ProductId });
    }
}

public sealed class InvoiceAdjustmentConfiguration : IEntityTypeConfiguration<InvoiceAdjustment>
{
    public void Configure(EntityTypeBuilder<InvoiceAdjustment> builder)
    {
        builder.ToTable("invoice_adjustments", t =>
        {
            t.HasCheckConstraint("ck_invoice_adjustments_type", "adjustment_type IN ('discount','charge','round_off')");
            t.HasCheckConstraint("ck_invoice_adjustments_sign",
                "(adjustment_type = 'discount' AND amount < 0) OR (adjustment_type = 'charge' AND amount > 0) "
                + "OR (adjustment_type = 'round_off' AND amount <> 0 AND amount > -1 AND amount < 1)");
        });
        builder.HasKey(x => x.InvoiceAdjustmentId);
        builder.Property(x => x.InvoiceAdjustmentId).ValueGeneratedNever();
        builder.Property(x => x.AdjustmentType).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.HasOne<Invoice>().WithMany(x => x.Adjustments)
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.InvoiceId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.InvoiceId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.InvoiceId });
    }
}

public sealed class InvoiceStatusHistoryConfiguration : IEntityTypeConfiguration<InvoiceStatusHistory>
{
    public void Configure(EntityTypeBuilder<InvoiceStatusHistory> builder)
    {
        builder.ToTable("invoice_status_history", t =>
        {
            t.HasCheckConstraint("ck_invoice_status_history_status", "new_status IN ('issued','cancelled') AND (previous_status IS NULL OR previous_status IN ('issued','cancelled'))");
            t.HasCheckConstraint("ck_invoice_status_history_payment_status",
                "new_payment_status IN ('unpaid','partially_paid','paid','cancelled') "
                + "AND (previous_payment_status IS NULL OR previous_payment_status IN ('unpaid','partially_paid','paid','cancelled'))");
        });
        builder.HasKey(x => x.InvoiceStatusHistoryId);
        builder.Property(x => x.InvoiceStatusHistoryId).ValueGeneratedNever();
        builder.Property(x => x.PreviousStatus).HasMaxLength(20);
        builder.Property(x => x.NewStatus).HasMaxLength(20).IsRequired();
        builder.Property(x => x.PreviousPaymentStatus).HasMaxLength(20);
        builder.Property(x => x.NewPaymentStatus).HasMaxLength(20).IsRequired();
        builder.Property(x => x.AmountPaid).HasPrecision(18, 2);
        builder.Property(x => x.OutstandingAmount).HasPrecision(18, 2);
        builder.Property(x => x.Remark).HasMaxLength(1000);
        builder.HasOne<Invoice>().WithMany(x => x.StatusHistory)
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.InvoiceId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.InvoiceId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.InvoiceId, x.ChangedAt });
    }
}

public sealed class PaymentMethodConfiguration : IEntityTypeConfiguration<PaymentMethod>
{
    public void Configure(EntityTypeBuilder<PaymentMethod> builder)
    {
        builder.ToTable("payment_methods", t =>
        {
            t.HasCheckConstraint("ck_payment_methods_code", "method_code ~ '^[a-z][a-z0-9_]{1,29}$'");
            t.HasCheckConstraint("ck_payment_methods_sort_order", "sort_order BETWEEN 0 AND 1000");
        });
        builder.HasKey(x => x.PaymentMethodId);
        builder.HasAlternateKey(x => new { x.TenantId, x.ShopId, x.PaymentMethodId });
        builder.Property(x => x.PaymentMethodId).ValueGeneratedNever();
        builder.Property(x => x.MethodCode).HasMaxLength(30).IsRequired();
        builder.Property(x => x.MethodName).HasMaxLength(60).IsRequired();
        builder.HasOne<Shop>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.MethodCode }).IsUnique()
            .HasDatabaseName("ux_payment_methods_shop_code");
    }
}

public sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("payments", t =>
        {
            t.HasCheckConstraint("ck_payments_status", "status IN ('recorded','reversed')");
            t.HasCheckConstraint("ck_payments_amounts",
                "amount > 0 AND allocated_amount >= 0 AND allocated_amount <= amount AND unallocated_amount = amount - allocated_amount");
            t.HasCheckConstraint("ck_payments_reversal",
                "(status = 'reversed') = (reversed_at IS NOT NULL AND reversed_by_user_id IS NOT NULL AND reversal_reason IS NOT NULL)");
            t.HasCheckConstraint("ck_payments_reversed_unallocated", "status <> 'reversed' OR allocated_amount = 0");
        });
        builder.HasKey(x => x.PaymentId);
        builder.HasAlternateKey(x => new { x.TenantId, x.ShopId, x.CustomerId, x.PaymentId });
        builder.Property(x => x.PaymentId).ValueGeneratedNever();
        builder.Property(x => x.PaymentNumber).HasMaxLength(40).IsRequired();
        builder.Property(x => x.MethodCodeSnapshot).HasMaxLength(30).IsRequired();
        builder.Property(x => x.MethodNameSnapshot).HasMaxLength(60).IsRequired();
        builder.Property(x => x.CurrencyCode).HasMaxLength(3).IsFixedLength().IsRequired();
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.AllocatedAmount).HasPrecision(18, 2);
        builder.Property(x => x.UnallocatedAmount).HasPrecision(18, 2);
        builder.Property(x => x.ReferenceNumber).HasMaxLength(100);
        builder.Property(x => x.Notes).HasMaxLength(1000);
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.ReversalReason).HasMaxLength(1000);
        builder.HasOne<PaymentMethod>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.PaymentMethodId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.PaymentMethodId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CustomerShopMapping>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.CustomerId, x.ShopId })
            .HasPrincipalKey(x => new { x.TenantId, x.CustomerId, x.ShopId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.PaymentNumber }).IsUnique()
            .HasDatabaseName("ux_payments_shop_payment_number");
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.CustomerId, x.PaymentDate });
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.PaymentDate });
    }
}

public sealed class PaymentAllocationConfiguration : IEntityTypeConfiguration<PaymentAllocation>
{
    public void Configure(EntityTypeBuilder<PaymentAllocation> builder)
    {
        builder.ToTable("payment_allocations", t =>
            t.HasCheckConstraint("ck_payment_allocations_amount",
                "(reverses_allocation_id IS NULL AND amount > 0) OR (reverses_allocation_id IS NOT NULL AND amount < 0 AND reason IS NOT NULL)"));
        builder.HasKey(x => x.PaymentAllocationId);
        builder.Property(x => x.PaymentAllocationId).ValueGeneratedNever();
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.Reason).HasMaxLength(1000);
        // Both keys include the customer, so a payment can only settle invoices of the same customer and shop.
        builder.HasOne(x => x.Payment).WithMany(x => x.Allocations)
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.CustomerId, x.PaymentId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.CustomerId, x.PaymentId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Invoice>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.CustomerId, x.InvoiceId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.CustomerId, x.InvoiceId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PaymentAllocation>().WithMany()
            .HasForeignKey(x => x.ReversesAllocationId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.ReversesAllocationId).IsUnique()
            .HasFilter("reverses_allocation_id IS NOT NULL")
            .HasDatabaseName("ux_payment_allocations_one_reversal");
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.InvoiceId });
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.PaymentId });
    }
}
