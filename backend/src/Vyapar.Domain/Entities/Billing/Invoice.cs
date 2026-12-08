using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Billing;

/// <summary>Lifecycle of the invoice document itself. Payment progress is tracked separately.</summary>
public static class InvoiceStatuses
{
    public const string Issued = "issued";
    public const string Cancelled = "cancelled";
}

/// <summary>
/// Stored payment status. <c>overdue</c> is never stored: it is derived from the due date when an
/// unpaid or partially paid invoice is read, so it can never go stale.
/// </summary>
public static class InvoicePaymentStatuses
{
    public const string Unpaid = "unpaid";
    public const string PartiallyPaid = "partially_paid";
    public const string Paid = "paid";
    public const string Overdue = "overdue";
    public const string Cancelled = "cancelled";

    public static bool IsKnown(string value) =>
        value is Unpaid or PartiallyPaid or Paid or Overdue or Cancelled;
}

public static class InvoiceTypes
{
    /// <summary>Every line of a normal order at its confirmed quantity.</summary>
    public const string FullOrder = "full_order";

    /// <summary>Recorded fulfilled quantities of a bulk order that were not invoiced before.</summary>
    public const string Fulfillment = "fulfillment";
}

public static class InvoiceAdjustmentTypes
{
    public const string Discount = "discount";
    public const string Charge = "charge";
    public const string RoundOff = "round_off";
}

/// <summary>
/// A tax invoice issued from a confirmed order. Amounts and descriptive details are snapshots taken
/// at issue time; later changes to the order, catalogue, prices, customer or GST setup never alter it.
/// </summary>
public sealed class Invoice : ITenantOwnedEntity
{
    public Guid InvoiceId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid CustomerId { get; set; }
    public Guid OrderId { get; set; }

    public required string InvoiceNumber { get; set; }

    /// <summary>Numbering period the number was drawn from, e.g. <c>2026-27</c>, or <c>all</c> when numbers never reset.</summary>
    public required string SequenceKey { get; set; }

    public long SequenceNumber { get; set; }
    public required string FinancialYear { get; set; }
    public required string InvoiceType { get; set; }
    public string Status { get; set; } = InvoiceStatuses.Issued;
    public string PaymentStatus { get; set; } = InvoicePaymentStatuses.Unpaid;

    public DateOnly InvoiceDate { get; set; }
    public DateOnly DueDate { get; set; }
    public int PaymentTermsDays { get; set; }
    public string? PaymentTerms { get; set; }

    public required string CurrencyCode { get; set; }
    public string? PlaceOfSupplyState { get; set; }
    public required string OrderNumberSnapshot { get; set; }
    public required string CustomerNameSnapshot { get; set; }

    /// <summary>JSON: shop name, legal name, address, GSTIN, PAN, phone, email and logo storage key at issue time.</summary>
    public required string ShopSnapshotJson { get; set; }

    /// <summary>JSON: customer code, name, company, GSTIN, billing address and contact details at issue time.</summary>
    public required string CustomerSnapshotJson { get; set; }

    public string? DeliveryAddressSnapshot { get; set; }

    public decimal Subtotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TaxableAmount { get; set; }
    public decimal CgstAmount { get; set; }
    public decimal SgstAmount { get; set; }
    public decimal IgstAmount { get; set; }
    public decimal TaxAmount { get; set; }

    /// <summary>Net of invoice-level adjustments: charges are positive, discounts negative, round-off either.</summary>
    public decimal AdjustmentAmount { get; set; }

    public decimal GrandTotal { get; set; }

    /// <summary>Sum of active payment allocations. Maintained in the same transaction as every allocation change.</summary>
    public decimal AmountPaid { get; set; }

    public decimal OutstandingAmount { get; set; }

    public string? Notes { get; set; }
    public string? TermsAndConditions { get; set; }
    public string? FooterText { get; set; }
    public string? PaymentInstructions { get; set; }
    public bool ShowLogo { get; set; }

    /// <summary>Increments whenever printed content changes (payments, cancellation) so a cached PDF is regenerated.</summary>
    public int DocumentVersion { get; set; } = 1;

    public string? PdfStorageKey { get; set; }
    public int? PdfDocumentVersion { get; set; }
    public DateTimeOffset? PdfGeneratedAt { get; set; }

    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? CancelledByUserId { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public string? CancellationReason { get; set; }

    public ICollection<InvoiceItem> Items { get; } = [];
    public ICollection<InvoiceAdjustment> Adjustments { get; } = [];
    public ICollection<InvoiceStatusHistory> StatusHistory { get; } = [];
}

public sealed class InvoiceItem : ITenantOwnedEntity
{
    public Guid InvoiceItemId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid InvoiceId { get; set; }
    public Guid OrderId { get; set; }
    public Guid OrderItemId { get; set; }
    public Guid? OrderFulfillmentId { get; set; }
    public Guid? OrderFulfillmentItemId { get; set; }
    public int LineNumber { get; set; }

    public Guid ProductId { get; set; }
    public Guid ProductSkuId { get; set; }
    public required string ProductNameSnapshot { get; set; }
    public required string SkuCodeSnapshot { get; set; }
    public string? VariantSnapshot { get; set; }
    public string? PackagingSnapshot { get; set; }
    public required string UnitNameSnapshot { get; set; }
    public string? HsnSacCode { get; set; }

    public decimal Quantity { get; set; }
    public decimal BaseUnitPrice { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TaxableAmount { get; set; }
    public decimal GstRate { get; set; }
    public bool IsTaxExempt { get; set; }
    public required string PriceMode { get; set; }
    public decimal CgstAmount { get; set; }
    public decimal SgstAmount { get; set; }
    public decimal IgstAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal FinalLineAmount { get; set; }

    public string? PriceSnapshotJson { get; set; }
    public string? TaxSnapshotJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Invoice Invoice { get; set; } = null!;
}

/// <summary>An invoice-level charge, discount or round-off applied after tax. Line prices are never changed.</summary>
public sealed class InvoiceAdjustment : ITenantOwnedEntity
{
    public Guid InvoiceAdjustmentId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid InvoiceId { get; set; }
    public required string AdjustmentType { get; set; }
    public required string Description { get; set; }

    /// <summary>Signed: charges are positive, discounts negative.</summary>
    public decimal Amount { get; set; }

    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Append-only audit of invoice and payment-status changes.</summary>
public sealed class InvoiceStatusHistory : ITenantOwnedEntity
{
    public Guid InvoiceStatusHistoryId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid InvoiceId { get; set; }
    public string? PreviousStatus { get; set; }
    public required string NewStatus { get; set; }
    public string? PreviousPaymentStatus { get; set; }
    public required string NewPaymentStatus { get; set; }
    public decimal AmountPaid { get; set; }
    public decimal OutstandingAmount { get; set; }
    public string? Remark { get; set; }
    public Guid ChangedByUserId { get; set; }
    public DateTimeOffset ChangedAt { get; set; } = DateTimeOffset.UtcNow;
}
