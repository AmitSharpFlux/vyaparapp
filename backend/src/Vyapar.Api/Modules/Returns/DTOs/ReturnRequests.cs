using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Returns.DTOs;

public sealed class SalesReturnItemRequest
{
    /// <summary>The invoice line being returned.</summary>
    [Required] public Guid InvoiceItemId { get; init; }

    [Range(typeof(decimal), "0.0001", "999999999999")] public decimal Quantity { get; init; }

    /// <summary>Condition reported by the customer: good, damaged, defective or supplier_return.</summary>
    [RegularExpression("^(good|damaged|defective|supplier_return)$")] public string? Condition { get; init; }

    [MaxLength(1000)] public string? Remarks { get; init; }
}

public sealed class CreateSalesReturnRequest
{
    /// <summary>The invoice the goods were sold on. Give either this or <see cref="OrderId"/>.</summary>
    public Guid? InvoiceId { get; init; }

    /// <summary>An order with exactly one issued invoice; the return is raised against that invoice.</summary>
    public Guid? OrderId { get; init; }

    /// <summary>Defaults to today in the shop's time zone; cannot be in the future or before the invoice date.</summary>
    public DateOnly? ReturnDate { get; init; }

    [Required, MaxLength(40)] public string ReasonCode { get; init; } = string.Empty;
    [MaxLength(2000)] public string? Remarks { get; init; }

    [Required, MinLength(1), MaxLength(100)]
    public IReadOnlyList<SalesReturnItemRequest> Items { get; init; } = [];

    /// <summary>Submit for approval straight away instead of saving a draft.</summary>
    public bool Submit { get; init; }
}

public sealed class UpdateSalesReturnRequest
{
    public DateOnly? ReturnDate { get; init; }
    [Required, MaxLength(40)] public string ReasonCode { get; init; } = string.Empty;
    [MaxLength(2000)] public string? Remarks { get; init; }

    [Required, MinLength(1), MaxLength(100)]
    public IReadOnlyList<SalesReturnItemRequest> Items { get; init; } = [];
}

public sealed class SalesReturnRemarkRequest
{
    [MaxLength(1000)] public string? Remark { get; init; }
}

public sealed class ApproveSalesReturnRequest
{
    [MaxLength(1000)] public string? Remark { get; init; }

    /// <summary>reverse_gst (default): the credit note reduces GST at the invoice's rates. value_only: no GST reduction.</summary>
    [RegularExpression("^(reverse_gst|value_only)$")] public string? GstTreatment { get; init; }
}

public sealed class SalesReturnReasonRequest
{
    [Required, MaxLength(1000)] public string Reason { get; init; } = string.Empty;
}

public sealed class IssueCreditNoteRequest
{
    /// <summary>Defaults to today; cannot be in the future or before the invoice date.</summary>
    public DateOnly? CreditNoteDate { get; init; }
}

public sealed class ReturnRefundRequest
{
    [Range(typeof(decimal), "0.01", "999999999999")] public decimal Amount { get; init; }
    [Required] public Guid PaymentMethodId { get; init; }
    public DateOnly? RefundDate { get; init; }
    [MaxLength(100)] public string? ReferenceNumber { get; init; }
    [MaxLength(1000)] public string? Remarks { get; init; }

    /// <summary>Optional: the payment on the original invoice that is being refunded.</summary>
    public Guid? OriginalPaymentId { get; init; }
}

public sealed class ReturnCustomerCreditRequest
{
    [Range(typeof(decimal), "0.01", "999999999999")] public decimal Amount { get; init; }
    [MaxLength(1000)] public string? Remarks { get; init; }
}

public sealed class ReplacementItemRequest
{
    [Required] public Guid ProductSkuId { get; init; }
    [Range(typeof(decimal), "0.0001", "999999999999")] public decimal Quantity { get; init; }
}

public sealed class CreateReplacementRequest
{
    [Required, MinLength(1), MaxLength(100)]
    public IReadOnlyList<ReplacementItemRequest> Items { get; init; } = [];

    [RegularExpression("^(delivery|collection)$")] public string FulfillmentType { get; init; } = "collection";
    public DateOnly? ExpectedFulfillmentDate { get; init; }
    [MaxLength(1000)] public string? Remarks { get; init; }
}

public sealed class StockDispositionItemRequest
{
    [Required] public Guid SalesReturnItemId { get; init; }
    [Required, RegularExpression("^(good|damaged|defective|supplier_return)$")] public string Condition { get; init; } = string.Empty;
    [Range(typeof(decimal), "0.0001", "999999999999")] public decimal Quantity { get; init; }
    [MaxLength(100)] public string? Location { get; init; }
    [MaxLength(1000)] public string? Notes { get; init; }
}

public sealed class RecordStockDispositionRequest
{
    [Required, MinLength(1), MaxLength(200)]
    public IReadOnlyList<StockDispositionItemRequest> Items { get; init; } = [];
}

public sealed class SalesReturnListRequest
{
    /// <summary>Matches the return number or the invoice number.</summary>
    [MaxLength(60)] public string? Number { get; init; }
    [MaxLength(200)] public string? Customer { get; init; }
    public Guid? CustomerId { get; init; }
    public Guid? InvoiceId { get; init; }
    public Guid? OrderId { get; init; }
    [RegularExpression("^(draft|pending_approval|approved|rejected|completed|cancelled)$")] public string? Status { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    [Range(1, 100000)] public int Page { get; init; } = 1;
    [Range(1, 100)] public int PageSize { get; init; } = 20;
}

public sealed class ApplyCustomerCreditRequest
{
    [Required] public Guid InvoiceId { get; init; }
    [Range(typeof(decimal), "0.01", "999999999999")] public decimal Amount { get; init; }
    [MaxLength(1000)] public string? Remarks { get; init; }
}

public sealed class CustomerCreditHistoryRequest
{
    [Range(1, 100000)] public int Page { get; init; } = 1;
    [Range(1, 100)] public int PageSize { get; init; } = 50;
}
