using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Returns;

public static class SalesReturnStatuses
{
    public const string Draft = "draft";
    public const string PendingApproval = "pending_approval";
    public const string Approved = "approved";
    public const string Rejected = "rejected";
    public const string Completed = "completed";
    public const string Cancelled = "cancelled";

    /// <summary>Returns whose quantities count against what can still be returned.</summary>
    public static readonly IReadOnlyList<string> Active = [Draft, PendingApproval, Approved, Completed];
}

public static class SalesReturnReasons
{
    public static readonly IReadOnlyList<string> All =
        ["damaged", "defective", "wrong_item", "quality_issue", "expired", "excess_quantity", "customer_changed_mind", "other"];
}

/// <summary>Physical condition of returned goods; decides whether they can be resold.</summary>
public static class ReturnStockConditions
{
    public const string Good = "good";
    public const string Damaged = "damaged";
    public const string Defective = "defective";
    public const string SupplierReturn = "supplier_return";
    public static readonly IReadOnlyList<string> All = [Good, Damaged, Defective, SupplierReturn];
}

/// <summary>
/// How a credit note treats GST. <c>reverse_gst</c> reduces output tax using the original invoice's rates and split;
/// <c>value_only</c> issues a commercial credit for the value without reducing tax (for example when the period for
/// a GST credit note has passed). Chosen per return by the approver; the default is <c>reverse_gst</c>.
/// </summary>
public static class ReturnGstTreatments
{
    public const string ReverseGst = "reverse_gst";
    public const string ValueOnly = "value_only";
}

public static class ReturnResolutionTypes
{
    public const string Refund = "refund";
    public const string CustomerCredit = "customer_credit";
    public const string Replacement = "replacement";
}

public static class ReturnInventoryStatuses
{
    /// <summary>The shop does not track inventory; nothing to update.</summary>
    public const string NotTracked = "not_tracked";

    /// <summary>Inventory is enabled but no stock module is installed yet; dispositions are recorded for it to apply.</summary>
    public const string PendingInventoryModule = "pending_inventory_module";

    public const string Applied = "applied";
}

/// <summary>
/// A customer's return of goods sold on an issued invoice. Quantities and amounts are derived from the invoice lines
/// (never the live catalogue), and the invoice itself is never changed.
/// </summary>
public sealed class SalesReturn : ITenantOwnedEntity
{
    public Guid SalesReturnId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public required string ReturnNumber { get; set; }
    public Guid CustomerId { get; set; }
    public Guid InvoiceId { get; set; }
    public Guid OrderId { get; set; }
    public required string InvoiceNumberSnapshot { get; set; }
    public required string CustomerNameSnapshot { get; set; }
    public string Status { get; set; } = SalesReturnStatuses.Draft;
    public DateOnly ReturnDate { get; set; }
    public required string ReasonCode { get; set; }
    public string? Remarks { get; set; }
    public string GstTreatment { get; set; } = ReturnGstTreatments.ReverseGst;
    public decimal TaxableAmount { get; set; }
    public decimal CgstAmount { get; set; }
    public decimal SgstAmount { get; set; }
    public decimal IgstAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal TotalAmount { get; set; }

    /// <summary>Sum of refunds, credits and replacement values applied so far. Never above <see cref="TotalAmount"/>.</summary>
    public decimal ResolvedAmount { get; set; }

    public string? InventoryStatus { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? SubmittedAt { get; set; }
    public Guid? ApprovedByUserId { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public Guid? RejectedByUserId { get; set; }
    public DateTimeOffset? RejectedAt { get; set; }
    public string? RejectionReason { get; set; }
    public Guid? CompletedByUserId { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public Guid? CancelledByUserId { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public string? CancellationReason { get; set; }

    public ICollection<SalesReturnItem> Items { get; } = [];
    public ICollection<SalesReturnApproval> Approvals { get; } = [];
    public ICollection<SalesReturnAttachment> Attachments { get; } = [];
    public ICollection<SalesReturnResolution> Resolutions { get; } = [];
    public ICollection<SalesReturnStockDisposition> Dispositions { get; } = [];
}

public sealed class SalesReturnItem : ITenantOwnedEntity
{
    public Guid SalesReturnItemId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid SalesReturnId { get; set; }
    public SalesReturn? SalesReturn { get; set; }
    public Guid InvoiceId { get; set; }
    public Guid InvoiceItemId { get; set; }
    public Guid OrderItemId { get; set; }
    public Guid ProductId { get; set; }
    public Guid ProductSkuId { get; set; }
    public required string ProductNameSnapshot { get; set; }
    public required string SkuCodeSnapshot { get; set; }
    public required string UnitNameSnapshot { get; set; }
    public string? HsnSacCode { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal TaxableAmount { get; set; }
    public decimal GstRate { get; set; }
    public bool IsTaxExempt { get; set; }
    public decimal CgstAmount { get; set; }
    public decimal SgstAmount { get; set; }
    public decimal IgstAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal TotalAmount { get; set; }

    /// <summary>Condition reported when the return was requested; the stock disposition records the inspected outcome.</summary>
    public string ReportedCondition { get; set; } = ReturnStockConditions.Good;

    public string? Remarks { get; set; }

    /// <summary>The original invoice line's GST snapshot, kept for the credit note.</summary>
    public string? TaxSnapshotJson { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Append-only workflow and approval history: who moved the return to which status, when and why.</summary>
public sealed class SalesReturnApproval : ITenantOwnedEntity
{
    public Guid SalesReturnApprovalId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid SalesReturnId { get; set; }
    public required string Action { get; set; }
    public string? PreviousStatus { get; set; }
    public required string NewStatus { get; set; }
    public string? Remark { get; set; }
    public Guid ActedByUserId { get; set; }
    public DateTimeOffset ActedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class SalesReturnAttachment : ITenantOwnedEntity
{
    public Guid SalesReturnAttachmentId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid SalesReturnId { get; set; }
    public required string StorageKey { get; set; }
    public required string FileName { get; set; }
    public required string ContentType { get; set; }
    public long SizeBytes { get; set; }
    public Guid UploadedByUserId { get; set; }
    public DateTimeOffset UploadedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>One way part (or all) of an approved return's value was settled: refund, customer credit or replacement.</summary>
public sealed class SalesReturnResolution : ITenantOwnedEntity
{
    public Guid SalesReturnResolutionId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid SalesReturnId { get; set; }
    public required string ResolutionType { get; set; }
    public decimal Amount { get; set; }
    public Guid? RefundTransactionId { get; set; }
    public Guid? CustomerCreditTransactionId { get; set; }
    public Guid? ReplacementOrderId { get; set; }
    public string? Remarks { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>What happened to the returned goods after inspection. Recorded after approval; applied to stock on completion.</summary>
public sealed class SalesReturnStockDisposition : ITenantOwnedEntity
{
    public Guid SalesReturnStockDispositionId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid SalesReturnId { get; set; }
    public Guid SalesReturnItemId { get; set; }
    public required string Condition { get; set; }
    public decimal Quantity { get; set; }

    /// <summary>True only for goods in good condition, which may be resold.</summary>
    public bool Restockable { get; set; }

    /// <summary>Stock bucket: <c>sellable</c>, <c>damaged</c>, <c>defective</c> or <c>supplier_return</c>, plus an optional location note.</summary>
    public required string StockBucket { get; set; }

    public string? Location { get; set; }
    public string? Notes { get; set; }
    public Guid RecordedByUserId { get; set; }
    public DateTimeOffset RecordedAt { get; set; } = DateTimeOffset.UtcNow;
}
