using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vyapar.Domain.Entities.Billing;
using Vyapar.Domain.Entities.Customers;
using Vyapar.Domain.Entities.Orders;
using Vyapar.Domain.Entities.Returns;
using Vyapar.Domain.Entities.Shops;

namespace Vyapar.Infrastructure.Persistence.Configurations.Returns;

// Returns, credit notes, refunds, customer credit and replacements are financial records: deletes are restricted
// everywhere, and the migration adds triggers that make history/ledger/credit-note/refund rows append-only, freeze
// return lines once a return leaves draft, keep terminal statuses terminal, cap returned quantities at the invoiced
// quantity, and validate the customer credit ledger's running balance.

internal static class ReturnsModel
{
    public static void Money<T>(EntityTypeBuilder<T> builder, params string[] properties) where T : class
    {
        foreach (var property in properties) builder.Property<decimal>(property).HasPrecision(18, 2);
    }

    public static void BelongsToShop<T>(EntityTypeBuilder<T> builder) where T : class =>
        builder.HasOne<Shop>().WithMany()
            .HasForeignKey("TenantId", "ShopId")
            .HasPrincipalKey(nameof(Shop.TenantId), nameof(Shop.ShopId))
            .OnDelete(DeleteBehavior.Restrict);

    public static void BelongsToReturn<T>(EntityTypeBuilder<T> builder) where T : class =>
        builder.HasOne<SalesReturn>().WithMany()
            .HasForeignKey("TenantId", "ShopId", "SalesReturnId")
            .HasPrincipalKey(nameof(SalesReturn.TenantId), nameof(SalesReturn.ShopId), nameof(SalesReturn.SalesReturnId))
            .OnDelete(DeleteBehavior.Restrict);
}

public sealed class SalesReturnConfiguration : IEntityTypeConfiguration<SalesReturn>
{
    public void Configure(EntityTypeBuilder<SalesReturn> builder)
    {
        builder.ToTable("sales_returns", t =>
        {
            t.HasCheckConstraint("ck_sales_returns_status",
                "status IN ('draft','pending_approval','approved','rejected','completed','cancelled')");
            t.HasCheckConstraint("ck_sales_returns_reason",
                "reason_code IN ('damaged','defective','wrong_item','quality_issue','expired','excess_quantity','customer_changed_mind','other')");
            t.HasCheckConstraint("ck_sales_returns_gst_treatment", "gst_treatment IN ('reverse_gst','value_only')");
            t.HasCheckConstraint("ck_sales_returns_amounts",
                "taxable_amount >= 0 AND cgst_amount >= 0 AND sgst_amount >= 0 AND igst_amount >= 0 "
                + "AND tax_amount = cgst_amount + sgst_amount + igst_amount AND total_amount = taxable_amount + tax_amount");
            t.HasCheckConstraint("ck_sales_returns_resolved", "resolved_amount >= 0 AND resolved_amount <= total_amount");
            t.HasCheckConstraint("ck_sales_returns_resolved_after_approval",
                "resolved_amount = 0 OR status IN ('approved','completed')");
            t.HasCheckConstraint("ck_sales_returns_approval",
                "status NOT IN ('approved','completed') OR (approved_at IS NOT NULL AND approved_by_user_id IS NOT NULL)");
            t.HasCheckConstraint("ck_sales_returns_rejection",
                "(status = 'rejected') = (rejected_at IS NOT NULL AND rejected_by_user_id IS NOT NULL AND rejection_reason IS NOT NULL)");
            t.HasCheckConstraint("ck_sales_returns_cancellation",
                "(status = 'cancelled') = (cancelled_at IS NOT NULL AND cancelled_by_user_id IS NOT NULL AND cancellation_reason IS NOT NULL)");
            t.HasCheckConstraint("ck_sales_returns_completion",
                "(status = 'completed') = (completed_at IS NOT NULL AND completed_by_user_id IS NOT NULL AND resolved_amount = total_amount AND inventory_status IS NOT NULL)");
            t.HasCheckConstraint("ck_sales_returns_inventory_status",
                "inventory_status IS NULL OR inventory_status IN ('not_tracked','pending_inventory_module','applied')");
        });
        builder.HasKey(x => x.SalesReturnId);
        builder.HasAlternateKey(x => new { x.TenantId, x.ShopId, x.SalesReturnId });
        builder.HasAlternateKey(x => new { x.TenantId, x.ShopId, x.InvoiceId, x.SalesReturnId });
        builder.Property(x => x.SalesReturnId).ValueGeneratedNever();
        builder.Property(x => x.ReturnNumber).HasMaxLength(40).IsRequired();
        builder.Property(x => x.InvoiceNumberSnapshot).HasMaxLength(60).IsRequired();
        builder.Property(x => x.CustomerNameSnapshot).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(30).IsRequired();
        builder.Property(x => x.ReasonCode).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Remarks).HasMaxLength(2000);
        builder.Property(x => x.GstTreatment).HasMaxLength(20).IsRequired();
        builder.Property(x => x.InventoryStatus).HasMaxLength(40);
        builder.Property(x => x.RejectionReason).HasMaxLength(1000);
        builder.Property(x => x.CancellationReason).HasMaxLength(1000);
        ReturnsModel.Money(builder, nameof(SalesReturn.TaxableAmount), nameof(SalesReturn.CgstAmount), nameof(SalesReturn.SgstAmount),
            nameof(SalesReturn.IgstAmount), nameof(SalesReturn.TaxAmount), nameof(SalesReturn.TotalAmount), nameof(SalesReturn.ResolvedAmount));
        ReturnsModel.BelongsToShop(builder);
        // The invoice must belong to the same shop and to the return's customer.
        builder.HasOne<Invoice>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.CustomerId, x.InvoiceId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.CustomerId, x.InvoiceId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Invoice>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.OrderId, x.InvoiceId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.OrderId, x.InvoiceId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.ReturnNumber }).IsUnique().HasDatabaseName("ux_sales_returns_shop_return_number");
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.Status, x.ReturnDate });
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.CustomerId, x.ReturnDate });
        builder.HasMany(x => x.Items).WithOne(x => x.SalesReturn)
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.InvoiceId, x.SalesReturnId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.InvoiceId, x.SalesReturnId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Approvals).WithOne()
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.SalesReturnId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.SalesReturnId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Attachments).WithOne()
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.SalesReturnId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.SalesReturnId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Resolutions).WithOne()
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.SalesReturnId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.SalesReturnId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Dispositions).WithOne()
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.SalesReturnId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.SalesReturnId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class SalesReturnItemConfiguration : IEntityTypeConfiguration<SalesReturnItem>
{
    public void Configure(EntityTypeBuilder<SalesReturnItem> builder)
    {
        builder.ToTable("sales_return_items", t =>
        {
            t.HasCheckConstraint("ck_sales_return_items_quantity", "quantity > 0");
            t.HasCheckConstraint("ck_sales_return_items_amounts",
                "unit_price >= 0 AND taxable_amount >= 0 AND cgst_amount >= 0 AND sgst_amount >= 0 AND igst_amount >= 0 "
                + "AND tax_amount = cgst_amount + sgst_amount + igst_amount AND total_amount = taxable_amount + tax_amount");
            t.HasCheckConstraint("ck_sales_return_items_condition",
                "reported_condition IN ('good','damaged','defective','supplier_return')");
        });
        builder.HasKey(x => x.SalesReturnItemId);
        builder.HasAlternateKey(x => new { x.TenantId, x.ShopId, x.SalesReturnId, x.SalesReturnItemId });
        builder.HasAlternateKey(x => new { x.TenantId, x.ShopId, x.SalesReturnItemId });
        builder.Property(x => x.SalesReturnItemId).ValueGeneratedNever();
        builder.Property(x => x.ProductNameSnapshot).HasMaxLength(200).IsRequired();
        builder.Property(x => x.SkuCodeSnapshot).HasMaxLength(100).IsRequired();
        builder.Property(x => x.UnitNameSnapshot).HasMaxLength(100).IsRequired();
        builder.Property(x => x.HsnSacCode).HasMaxLength(20);
        builder.Property(x => x.Quantity).HasPrecision(18, 4);
        builder.Property(x => x.GstRate).HasPrecision(7, 4);
        builder.Property(x => x.ReportedCondition).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Remarks).HasMaxLength(1000);
        builder.Property(x => x.TaxSnapshotJson).HasColumnType("jsonb");
        ReturnsModel.Money(builder, nameof(SalesReturnItem.UnitPrice), nameof(SalesReturnItem.TaxableAmount), nameof(SalesReturnItem.CgstAmount),
            nameof(SalesReturnItem.SgstAmount), nameof(SalesReturnItem.IgstAmount), nameof(SalesReturnItem.TaxAmount), nameof(SalesReturnItem.TotalAmount));
        // The returned line must be a line of the return's invoice.
        builder.HasOne<InvoiceItem>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.InvoiceId, x.InvoiceItemId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.InvoiceId, x.InvoiceItemId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.SalesReturnId, x.InvoiceItemId }).IsUnique().HasDatabaseName("ux_sales_return_items_line_once");
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.InvoiceItemId });
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.ProductSkuId });
    }
}

public sealed class SalesReturnApprovalConfiguration : IEntityTypeConfiguration<SalesReturnApproval>
{
    public void Configure(EntityTypeBuilder<SalesReturnApproval> builder)
    {
        builder.ToTable("sales_return_approvals", t => t.HasCheckConstraint("ck_sales_return_approvals_action",
            "action IN ('created','updated','submitted','approved','rejected','cancelled','completed','credit_note_issued','refunded','credited','replaced','stock_disposed','attachment_added')"));
        builder.HasKey(x => x.SalesReturnApprovalId);
        builder.Property(x => x.SalesReturnApprovalId).ValueGeneratedNever();
        builder.Property(x => x.Action).HasMaxLength(30).IsRequired();
        builder.Property(x => x.PreviousStatus).HasMaxLength(30);
        builder.Property(x => x.NewStatus).HasMaxLength(30).IsRequired();
        builder.Property(x => x.Remark).HasMaxLength(1000);
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.SalesReturnId, x.ActedAt });
    }
}

public sealed class SalesReturnAttachmentConfiguration : IEntityTypeConfiguration<SalesReturnAttachment>
{
    public void Configure(EntityTypeBuilder<SalesReturnAttachment> builder)
    {
        builder.ToTable("sales_return_attachments", t => t.HasCheckConstraint("ck_sales_return_attachments_size", "size_bytes > 0"));
        builder.HasKey(x => x.SalesReturnAttachmentId);
        builder.Property(x => x.SalesReturnAttachmentId).ValueGeneratedNever();
        builder.Property(x => x.StorageKey).HasMaxLength(500).IsRequired();
        builder.Property(x => x.FileName).HasMaxLength(255).IsRequired();
        builder.Property(x => x.ContentType).HasMaxLength(100).IsRequired();
    }
}

public sealed class SalesReturnResolutionConfiguration : IEntityTypeConfiguration<SalesReturnResolution>
{
    public void Configure(EntityTypeBuilder<SalesReturnResolution> builder)
    {
        builder.ToTable("sales_return_resolutions", t =>
        {
            t.HasCheckConstraint("ck_sales_return_resolutions_type", "resolution_type IN ('refund','customer_credit','replacement')");
            t.HasCheckConstraint("ck_sales_return_resolutions_amount", "amount > 0");
            t.HasCheckConstraint("ck_sales_return_resolutions_link",
                "(resolution_type = 'refund' AND refund_transaction_id IS NOT NULL) "
                + "OR (resolution_type = 'customer_credit' AND customer_credit_transaction_id IS NOT NULL) "
                + "OR (resolution_type = 'replacement' AND replacement_order_id IS NOT NULL)");
        });
        builder.HasKey(x => x.SalesReturnResolutionId);
        builder.Property(x => x.SalesReturnResolutionId).ValueGeneratedNever();
        builder.Property(x => x.ResolutionType).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Remarks).HasMaxLength(1000);
        ReturnsModel.Money(builder, nameof(SalesReturnResolution.Amount));
        builder.HasOne<RefundTransaction>().WithMany().HasForeignKey(x => x.RefundTransactionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CustomerCreditTransaction>().WithMany().HasForeignKey(x => x.CustomerCreditTransactionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ReplacementOrder>().WithMany().HasForeignKey(x => x.ReplacementOrderId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class SalesReturnStockDispositionConfiguration : IEntityTypeConfiguration<SalesReturnStockDisposition>
{
    public void Configure(EntityTypeBuilder<SalesReturnStockDisposition> builder)
    {
        builder.ToTable("sales_return_stock_dispositions", t =>
        {
            t.HasCheckConstraint("ck_sales_return_stock_dispositions_condition", "condition IN ('good','damaged','defective','supplier_return')");
            t.HasCheckConstraint("ck_sales_return_stock_dispositions_quantity", "quantity > 0");
            t.HasCheckConstraint("ck_sales_return_stock_dispositions_bucket",
                "stock_bucket = CASE condition WHEN 'good' THEN 'sellable' ELSE condition END");
            t.HasCheckConstraint("ck_sales_return_stock_dispositions_restockable", "restockable = (condition = 'good')");
        });
        builder.HasKey(x => x.SalesReturnStockDispositionId);
        builder.Property(x => x.SalesReturnStockDispositionId).ValueGeneratedNever();
        builder.Property(x => x.Condition).HasMaxLength(20).IsRequired();
        builder.Property(x => x.StockBucket).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Location).HasMaxLength(100);
        builder.Property(x => x.Notes).HasMaxLength(1000);
        builder.Property(x => x.Quantity).HasPrecision(18, 4);
        builder.HasOne<SalesReturnItem>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.SalesReturnId, x.SalesReturnItemId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.SalesReturnId, x.SalesReturnItemId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class CreditNoteConfiguration : IEntityTypeConfiguration<CreditNote>
{
    public void Configure(EntityTypeBuilder<CreditNote> builder)
    {
        builder.ToTable("credit_notes", t =>
        {
            t.HasCheckConstraint("ck_credit_notes_gst_treatment", "gst_treatment IN ('reverse_gst','value_only')");
            t.HasCheckConstraint("ck_credit_notes_amounts",
                "taxable_amount >= 0 AND cgst_amount >= 0 AND sgst_amount >= 0 AND igst_amount >= 0 "
                + "AND tax_amount = cgst_amount + sgst_amount + igst_amount AND total_amount = taxable_amount + tax_amount AND total_amount > 0");
            t.HasCheckConstraint("ck_credit_notes_value_only_tax", "gst_treatment <> 'value_only' OR tax_amount = 0");
            t.HasCheckConstraint("ck_credit_notes_sequence_number", "sequence_number >= 1");
            t.HasCheckConstraint("ck_credit_notes_document_version", "document_version >= 1");
        });
        builder.HasKey(x => x.CreditNoteId);
        builder.HasAlternateKey(x => new { x.TenantId, x.ShopId, x.CreditNoteId });
        builder.Property(x => x.CreditNoteId).ValueGeneratedNever();
        builder.Property(x => x.CreditNoteNumber).HasMaxLength(60).IsRequired();
        builder.Property(x => x.SequenceKey).HasMaxLength(20).IsRequired();
        builder.Property(x => x.FinancialYear).HasMaxLength(20).IsRequired();
        builder.Property(x => x.InvoiceNumberSnapshot).HasMaxLength(60).IsRequired();
        builder.Property(x => x.ReturnNumberSnapshot).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(200).IsRequired();
        builder.Property(x => x.GstTreatment).HasMaxLength(20).IsRequired();
        builder.Property(x => x.PlaceOfSupplyState).HasMaxLength(100);
        builder.Property(x => x.CurrencyCode).HasMaxLength(3).IsFixedLength().IsRequired();
        builder.Property(x => x.ShopSnapshotJson).HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.CustomerSnapshotJson).HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.FooterText).HasMaxLength(500);
        builder.Property(x => x.PdfStorageKey).HasMaxLength(500);
        ReturnsModel.Money(builder, nameof(CreditNote.TaxableAmount), nameof(CreditNote.CgstAmount), nameof(CreditNote.SgstAmount),
            nameof(CreditNote.IgstAmount), nameof(CreditNote.TaxAmount), nameof(CreditNote.TotalAmount));
        builder.HasOne<SalesReturn>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.InvoiceId, x.SalesReturnId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.InvoiceId, x.SalesReturnId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.SalesReturnId).IsUnique().HasDatabaseName("ux_credit_notes_one_per_return");
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.CreditNoteNumber }).IsUnique().HasDatabaseName("ux_credit_notes_shop_number");
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.InvoiceId });
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.CreditNoteDate });
        builder.HasMany(x => x.Items).WithOne(x => x.CreditNote)
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.CreditNoteId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.CreditNoteId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class CreditNoteItemConfiguration : IEntityTypeConfiguration<CreditNoteItem>
{
    public void Configure(EntityTypeBuilder<CreditNoteItem> builder)
    {
        builder.ToTable("credit_note_items", t =>
        {
            t.HasCheckConstraint("ck_credit_note_items_quantity", "quantity > 0");
            t.HasCheckConstraint("ck_credit_note_items_amounts",
                "taxable_amount >= 0 AND tax_amount = cgst_amount + sgst_amount + igst_amount AND total_amount = taxable_amount + tax_amount");
        });
        builder.HasKey(x => x.CreditNoteItemId);
        builder.Property(x => x.CreditNoteItemId).ValueGeneratedNever();
        builder.Property(x => x.ProductNameSnapshot).HasMaxLength(200).IsRequired();
        builder.Property(x => x.SkuCodeSnapshot).HasMaxLength(100).IsRequired();
        builder.Property(x => x.UnitNameSnapshot).HasMaxLength(100).IsRequired();
        builder.Property(x => x.HsnSacCode).HasMaxLength(20);
        builder.Property(x => x.Quantity).HasPrecision(18, 4);
        builder.Property(x => x.GstRate).HasPrecision(7, 4);
        builder.Property(x => x.TaxSnapshotJson).HasColumnType("jsonb");
        ReturnsModel.Money(builder, nameof(CreditNoteItem.UnitPrice), nameof(CreditNoteItem.TaxableAmount), nameof(CreditNoteItem.CgstAmount),
            nameof(CreditNoteItem.SgstAmount), nameof(CreditNoteItem.IgstAmount), nameof(CreditNoteItem.TaxAmount), nameof(CreditNoteItem.TotalAmount));
        builder.HasOne<SalesReturnItem>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.SalesReturnItemId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.SalesReturnItemId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InvoiceItem>().WithMany().HasForeignKey(x => x.InvoiceItemId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class CustomerCreditTransactionConfiguration : IEntityTypeConfiguration<CustomerCreditTransaction>
{
    public void Configure(EntityTypeBuilder<CustomerCreditTransaction> builder)
    {
        builder.ToTable("customer_credit_transactions", t =>
        {
            t.HasCheckConstraint("ck_customer_credit_transactions_type", "transaction_type IN ('credit_issued','credit_applied','credit_restored')");
            t.HasCheckConstraint("ck_customer_credit_transactions_sign",
                "(transaction_type = 'credit_applied' AND amount < 0) OR (transaction_type <> 'credit_applied' AND amount > 0)");
            t.HasCheckConstraint("ck_customer_credit_transactions_balance", "balance_after >= 0");
            t.HasCheckConstraint("ck_customer_credit_transactions_entry", "entry_number >= 1");
        });
        builder.HasKey(x => x.CustomerCreditTransactionId);
        builder.Property(x => x.CustomerCreditTransactionId).ValueGeneratedNever();
        builder.Property(x => x.TransactionType).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Remarks).HasMaxLength(1000);
        ReturnsModel.Money(builder, nameof(CustomerCreditTransaction.Amount), nameof(CustomerCreditTransaction.BalanceAfter));
        builder.HasOne<CustomerShopMapping>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.CustomerId, x.ShopId })
            .HasPrincipalKey(x => new { x.TenantId, x.CustomerId, x.ShopId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SalesReturn>().WithMany().HasForeignKey(x => x.SalesReturnId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CreditNote>().WithMany().HasForeignKey(x => x.CreditNoteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Invoice>().WithMany().HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Payment>().WithMany().HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.CustomerId, x.EntryNumber }).IsUnique()
            .HasDatabaseName("ux_customer_credit_transactions_entry");
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.CreatedAt });
    }
}

public sealed class RefundTransactionConfiguration : IEntityTypeConfiguration<RefundTransaction>
{
    public void Configure(EntityTypeBuilder<RefundTransaction> builder)
    {
        builder.ToTable("refund_transactions", t => t.HasCheckConstraint("ck_refund_transactions_amount", "amount > 0"));
        builder.HasKey(x => x.RefundTransactionId);
        builder.Property(x => x.RefundTransactionId).ValueGeneratedNever();
        builder.Property(x => x.RefundNumber).HasMaxLength(40).IsRequired();
        builder.Property(x => x.MethodCodeSnapshot).HasMaxLength(30).IsRequired();
        builder.Property(x => x.MethodNameSnapshot).HasMaxLength(60).IsRequired();
        builder.Property(x => x.ReferenceNumber).HasMaxLength(100);
        builder.Property(x => x.Remarks).HasMaxLength(1000);
        ReturnsModel.Money(builder, nameof(RefundTransaction.Amount));
        builder.HasOne<SalesReturn>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.InvoiceId, x.SalesReturnId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.InvoiceId, x.SalesReturnId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CreditNote>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.CreditNoteId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.CreditNoteId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PaymentMethod>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.PaymentMethodId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.PaymentMethodId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Payment>().WithMany().HasForeignKey(x => x.OriginalPaymentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.RefundNumber }).IsUnique().HasDatabaseName("ux_refund_transactions_shop_number");
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.InvoiceId });
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.SalesReturnId });
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.RefundDate });
    }
}

public sealed class ReplacementOrderConfiguration : IEntityTypeConfiguration<ReplacementOrder>
{
    public void Configure(EntityTypeBuilder<ReplacementOrder> builder)
    {
        builder.ToTable("replacement_orders", t =>
        {
            t.HasCheckConstraint("ck_replacement_orders_amounts",
                "replacement_value >= 0 AND applied_return_amount >= 0 AND applied_return_amount <= replacement_value "
                + "AND price_difference = replacement_value - applied_return_amount");
        });
        builder.HasKey(x => x.ReplacementOrderId);
        builder.Property(x => x.ReplacementOrderId).ValueGeneratedNever();
        builder.Property(x => x.OrderNumberSnapshot).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Remarks).HasMaxLength(1000);
        ReturnsModel.Money(builder, nameof(ReplacementOrder.ReplacementValue), nameof(ReplacementOrder.AppliedReturnAmount),
            nameof(ReplacementOrder.PriceDifference));
        ReturnsModel.BelongsToReturn(builder);
        builder.HasOne<Order>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.OrderId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.OrderId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CustomerCreditTransaction>().WithMany().HasForeignKey(x => x.CustomerCreditTransactionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.OrderId).IsUnique().HasDatabaseName("ux_replacement_orders_order");
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.SalesReturnId });
    }
}
