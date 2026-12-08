using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Returns;

/// <summary>
/// GST credit note for an approved return. Amounts come from the original invoice lines' snapshots, pro rata to the
/// returned quantity; the invoice is referenced, never changed. One credit note per return.
/// </summary>
public sealed class CreditNote : ITenantOwnedEntity
{
    public Guid CreditNoteId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public required string CreditNoteNumber { get; set; }
    public required string SequenceKey { get; set; }
    public long SequenceNumber { get; set; }
    public required string FinancialYear { get; set; }
    public Guid SalesReturnId { get; set; }
    public Guid InvoiceId { get; set; }
    public Guid OrderId { get; set; }
    public Guid CustomerId { get; set; }
    public required string InvoiceNumberSnapshot { get; set; }
    public DateOnly InvoiceDateSnapshot { get; set; }
    public required string ReturnNumberSnapshot { get; set; }
    public DateOnly CreditNoteDate { get; set; }
    public required string Reason { get; set; }
    public required string GstTreatment { get; set; }
    public string? PlaceOfSupplyState { get; set; }
    public required string CurrencyCode { get; set; }
    public required string ShopSnapshotJson { get; set; }
    public required string CustomerSnapshotJson { get; set; }
    public decimal TaxableAmount { get; set; }
    public decimal CgstAmount { get; set; }
    public decimal SgstAmount { get; set; }
    public decimal IgstAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public bool ShowLogo { get; set; } = true;
    public string? FooterText { get; set; }
    public string? PdfStorageKey { get; set; }
    public int? PdfDocumentVersion { get; set; }
    public DateTimeOffset? PdfGeneratedAt { get; set; }
    public int DocumentVersion { get; set; } = 1;
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public ICollection<CreditNoteItem> Items { get; } = [];
}

public sealed class CreditNoteItem : ITenantOwnedEntity
{
    public Guid CreditNoteItemId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid CreditNoteId { get; set; }
    public CreditNote? CreditNote { get; set; }
    public Guid SalesReturnItemId { get; set; }
    public Guid InvoiceItemId { get; set; }
    public int LineNumber { get; set; }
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

    /// <summary>The original invoice line's GST snapshot (rate, split, place of supply) this credit refers to.</summary>
    public string? TaxSnapshotJson { get; set; }
}

public static class CustomerCreditTransactionTypes
{
    /// <summary>Credit from an approved return (customer credit or replacement resolution).</summary>
    public const string Issued = "credit_issued";

    /// <summary>Credit used to pay an invoice (recorded as a payment with the customer_credit method).</summary>
    public const string Applied = "credit_applied";

    /// <summary>Credit given back because the payment that used it was reversed.</summary>
    public const string Restored = "credit_restored";
}

/// <summary>
/// Append-only customer credit ledger per shop. Each row carries the running balance; the database checks that every
/// entry continues the previous one (entry number + 1, balance = previous + amount, never negative).
/// </summary>
public sealed class CustomerCreditTransaction : ITenantOwnedEntity
{
    public Guid CustomerCreditTransactionId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid CustomerId { get; set; }
    public long EntryNumber { get; set; }
    public required string TransactionType { get; set; }

    /// <summary>Positive adds credit, negative uses it.</summary>
    public decimal Amount { get; set; }

    public decimal BalanceAfter { get; set; }
    public Guid? SalesReturnId { get; set; }
    public Guid? CreditNoteId { get; set; }
    public Guid? InvoiceId { get; set; }
    public Guid? PaymentId { get; set; }
    public Guid? ReplacementOrderId { get; set; }
    public string? Remarks { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Money paid back to a customer for an approved return, linked to the invoice and optionally the original payment.</summary>
public sealed class RefundTransaction : ITenantOwnedEntity
{
    public Guid RefundTransactionId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public required string RefundNumber { get; set; }
    public Guid SalesReturnId { get; set; }
    public Guid CreditNoteId { get; set; }
    public Guid InvoiceId { get; set; }
    public Guid CustomerId { get; set; }
    public Guid? OriginalPaymentId { get; set; }
    public Guid PaymentMethodId { get; set; }
    public required string MethodCodeSnapshot { get; set; }
    public required string MethodNameSnapshot { get; set; }
    public decimal Amount { get; set; }
    public DateOnly RefundDate { get; set; }
    public string? ReferenceNumber { get; set; }
    public string? Remarks { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// A replacement supplied for a return: a new order priced by the normal order workflow. The return value applied to
/// it is issued as customer credit for the replacement invoice; <see cref="PriceDifference"/> is what the customer
/// still pays (positive) for the replacement.
/// </summary>
public sealed class ReplacementOrder : ITenantOwnedEntity
{
    public Guid ReplacementOrderId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid SalesReturnId { get; set; }
    public Guid OrderId { get; set; }
    public required string OrderNumberSnapshot { get; set; }
    public decimal ReplacementValue { get; set; }
    public decimal AppliedReturnAmount { get; set; }
    public decimal PriceDifference { get; set; }
    public Guid? CustomerCreditTransactionId { get; set; }
    public string? Remarks { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
