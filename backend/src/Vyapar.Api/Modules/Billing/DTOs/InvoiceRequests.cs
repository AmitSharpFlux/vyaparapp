using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Billing.DTOs;

public sealed class InvoiceAdjustmentRequest
{
    /// <summary><c>discount</c> (reduces the total; needs <c>pricing.override</c>) or <c>charge</c> (adds, e.g. delivery).</summary>
    [Required, RegularExpression("^(discount|charge)$")]
    public string AdjustmentType { get; init; } = string.Empty;

    [Required, MaxLength(200)] public string Description { get; init; } = string.Empty;

    /// <summary>Positive amount; the sign follows the adjustment type.</summary>
    [Range(typeof(decimal), "0.01", "999999999999")]
    public decimal Amount { get; init; }
}

public class GenerateInvoiceRequest
{
    /// <summary>Defaults to today in the shop's time zone. Cannot be in the future or before the order date.</summary>
    public DateOnly? InvoiceDate { get; init; }

    /// <summary>Defaults to the customer's credit terms, else the shop's default payment terms.</summary>
    [Range(0, 365)] public int? PaymentTermsDays { get; init; }

    [MaxLength(200)] public string? PaymentTerms { get; init; }
    [MaxLength(2000)] public string? Notes { get; init; }

    /// <summary>Overrides the shop's default terms and conditions for this invoice.</summary>
    [MaxLength(2000)] public string? TermsAndConditions { get; init; }

    [MaxLength(10)] public IReadOnlyList<InvoiceAdjustmentRequest> Adjustments { get; init; } = [];

    /// <summary>Round the grand total to the nearest rupee and record the difference as a round-off line.</summary>
    public bool RoundOff { get; init; }
}

public sealed class GenerateFulfillmentInvoiceRequest : GenerateInvoiceRequest
{
    /// <summary>Fulfillments to bill. Omit to bill every recorded fulfilled quantity that has not been invoiced yet.</summary>
    [MaxLength(100)] public IReadOnlyList<Guid>? FulfillmentIds { get; init; }
}

public sealed class CancelInvoiceRequest
{
    [Required, MaxLength(1000)] public string Reason { get; init; } = string.Empty;
}

public sealed class InvoiceListRequest
{
    [MaxLength(60)] public string? InvoiceNumber { get; init; }
    [MaxLength(200)] public string? Customer { get; init; }
    public Guid? CustomerId { get; init; }
    public Guid? OrderId { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public DateOnly? DueFrom { get; init; }
    public DateOnly? DueTo { get; init; }

    [RegularExpression("^(unpaid|partially_paid|paid|overdue|cancelled)$")]
    public string? PaymentStatus { get; init; }

    [Range(1, 100000)] public int Page { get; init; } = 1;
    [Range(1, 100)] public int PageSize { get; init; } = 20;
}

public sealed class OutstandingInvoicesRequest
{
    [MaxLength(200)] public string? Customer { get; init; }
    public Guid? CustomerId { get; init; }
    public bool OverdueOnly { get; init; }
    [Range(1, 100000)] public int Page { get; init; } = 1;
    [Range(1, 100)] public int PageSize { get; init; } = 20;
}

public sealed class CustomerBalanceListRequest
{
    [MaxLength(200)] public string? Customer { get; init; }
    public bool OutstandingOnly { get; init; } = true;
    [Range(1, 100000)] public int Page { get; init; } = 1;
    [Range(1, 100)] public int PageSize { get; init; } = 20;
}

public sealed class UpdateInvoiceNumberingRequest
{
    [MaxLength(20), RegularExpression("^[A-Za-z0-9/_-]*$", ErrorMessage = "Prefix may contain letters, digits, '/', '_' and '-' only.")]
    public string Prefix { get; init; } = string.Empty;

    [Range(0, 10)] public int MinimumDigits { get; init; }

    [Required, RegularExpression("^(none|fy_start_yy|fy_end_yy|fy_full|custom)$")]
    public string SuffixMode { get; init; } = "fy_start_yy";

    [MaxLength(20), RegularExpression("^[A-Za-z0-9/_-]*$", ErrorMessage = "Suffix may contain letters, digits, '/', '_' and '-' only.")]
    public string? CustomSuffix { get; init; }

    [RegularExpression("^[-/_]?$", ErrorMessage = "Separator must be '-', '/', '_' or empty.")]
    public string SuffixSeparator { get; init; } = "-";

    [Range(1, 12)] public int FinancialYearStartMonth { get; init; } = 4;
    public bool ResetEveryFinancialYear { get; init; } = true;
    [Range(1, 999_999_999_999)] public long StartingNumber { get; init; } = 1;
    [Required, MaxLength(500)] public string Reason { get; init; } = string.Empty;
}

public sealed class ResetInvoiceSequenceRequest
{
    /// <summary>The next invoice number to issue. Must be above every number already issued in the period.</summary>
    [Range(1, 999_999_999_999)] public long NextNumber { get; init; }

    /// <summary>Financial-year label such as <c>2026-27</c>; defaults to the current financial year.</summary>
    [MaxLength(20)] public string? FinancialYear { get; init; }

    [Required, MaxLength(500)] public string Reason { get; init; } = string.Empty;
}
