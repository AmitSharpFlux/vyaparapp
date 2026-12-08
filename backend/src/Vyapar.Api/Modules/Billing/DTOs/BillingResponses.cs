using System.Text.Json;

namespace Vyapar.Api.Modules.Billing.DTOs;

public sealed record InvoiceItemResponse(
    Guid InvoiceItemId,
    int LineNumber,
    Guid OrderItemId,
    Guid? OrderFulfillmentId,
    Guid ProductId,
    Guid ProductSkuId,
    string ProductName,
    string SkuCode,
    string? Variant,
    string? Packaging,
    string Unit,
    string? HsnSacCode,
    decimal Quantity,
    decimal BaseUnitPrice,
    decimal UnitPrice,
    decimal DiscountAmount,
    decimal TaxableAmount,
    decimal GstRate,
    bool IsTaxExempt,
    string PriceMode,
    decimal CgstAmount,
    decimal SgstAmount,
    decimal IgstAmount,
    decimal TaxAmount,
    decimal FinalLineAmount,
    JsonElement? TaxSnapshot);

public sealed record InvoiceAdjustmentResponse(Guid InvoiceAdjustmentId, string AdjustmentType, string Description, decimal Amount);

public sealed record InvoiceStatusHistoryResponse(
    Guid InvoiceStatusHistoryId,
    string? PreviousStatus,
    string NewStatus,
    string? PreviousPaymentStatus,
    string NewPaymentStatus,
    decimal AmountPaid,
    decimal OutstandingAmount,
    string? Remark,
    Guid ChangedByUserId,
    string? ChangedByName,
    DateTimeOffset ChangedAt);

public sealed record InvoicePaymentResponse(
    Guid PaymentAllocationId,
    Guid PaymentId,
    string PaymentNumber,
    DateOnly PaymentDate,
    string PaymentMethod,
    string? ReferenceNumber,
    decimal Amount,
    bool IsReversal,
    bool IsReversed,
    string? Reason,
    string PaymentStatus,
    DateTimeOffset CreatedAt);

public sealed record GstBreakdownResponse(
    decimal GstRate, string? HsnSacCode, decimal TaxableAmount, decimal CgstAmount, decimal SgstAmount, decimal IgstAmount, decimal TaxAmount);

public sealed record InvoiceResponse(
    Guid InvoiceId,
    string InvoiceNumber,
    string FinancialYear,
    string InvoiceType,
    string Status,
    string PaymentStatus,
    bool IsOverdue,
    int DaysOverdue,
    DateOnly InvoiceDate,
    DateOnly DueDate,
    int PaymentTermsDays,
    string? PaymentTerms,
    Guid OrderId,
    string OrderNumber,
    Guid CustomerId,
    string CustomerName,
    string CurrencyCode,
    string? PlaceOfSupplyState,
    JsonElement Seller,
    JsonElement Customer,
    JsonElement? DeliveryAddress,
    decimal Subtotal,
    decimal DiscountAmount,
    decimal TaxableAmount,
    decimal CgstAmount,
    decimal SgstAmount,
    decimal IgstAmount,
    decimal TaxAmount,
    decimal AdjustmentAmount,
    decimal GrandTotal,
    decimal AmountPaid,
    decimal OutstandingAmount,
    string AmountInWords,
    string? Notes,
    string? TermsAndConditions,
    string? FooterText,
    string? PaymentInstructions,
    Guid CreatedByUserId,
    DateTimeOffset CreatedAt,
    Guid? CancelledByUserId,
    DateTimeOffset? CancelledAt,
    string? CancellationReason,
    IReadOnlyList<InvoiceItemResponse> Items,
    IReadOnlyList<InvoiceAdjustmentResponse> Adjustments,
    IReadOnlyList<GstBreakdownResponse> GstBreakdown,
    IReadOnlyList<InvoicePaymentResponse> Payments,
    IReadOnlyList<InvoiceStatusHistoryResponse> History);

public sealed record InvoiceListItemResponse(
    Guid InvoiceId,
    string InvoiceNumber,
    string InvoiceType,
    string Status,
    string PaymentStatus,
    DateOnly InvoiceDate,
    DateOnly DueDate,
    int DaysOverdue,
    Guid CustomerId,
    string CustomerName,
    Guid OrderId,
    string OrderNumber,
    string CurrencyCode,
    decimal GrandTotal,
    decimal AmountPaid,
    decimal OutstandingAmount);

public sealed record InvoiceTotalsResponse(int Count, decimal GrandTotal, decimal AmountPaid, decimal OutstandingAmount);

public sealed record InvoicePageResponse(
    IReadOnlyList<InvoiceListItemResponse> Items, int Page, int PageSize, int TotalCount, int TotalPages, InvoiceTotalsResponse Totals);

public sealed record AgeingBucketResponse(string Bucket, decimal Amount, int Count);

public sealed record OutstandingInvoicesResponse(
    IReadOnlyList<InvoiceListItemResponse> Items, int Page, int PageSize, int TotalCount, int TotalPages,
    InvoiceTotalsResponse Totals, IReadOnlyList<AgeingBucketResponse> Ageing);

public sealed record InvoiceableLineResponse(
    Guid OrderItemId,
    Guid? OrderFulfillmentId,
    int? FulfillmentNumber,
    DateOnly? FulfilledDate,
    Guid ProductSkuId,
    string ProductName,
    string SkuCode,
    string Unit,
    decimal OrderedQuantity,
    decimal InvoicedQuantity,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountAmount,
    decimal TaxableAmount,
    decimal GstRate,
    decimal TaxAmount,
    decimal FinalLineAmount);

public sealed record InvoiceableOrderResponse(
    Guid OrderId,
    string OrderNumber,
    bool IsBulkOrder,
    string OrderStatus,
    Guid CustomerId,
    string CustomerName,
    bool CanInvoice,
    string? BlockedReason,
    string? BlockedCode,
    int DefaultPaymentTermsDays,
    string? DefaultTermsAndConditions,
    IReadOnlyList<InvoiceableLineResponse> Lines,
    decimal TaxableAmount,
    decimal TaxAmount,
    decimal Total,
    IReadOnlyList<InvoiceListItemResponse> Invoices);

public sealed record PaymentAllocationResponse(
    Guid PaymentAllocationId,
    Guid InvoiceId,
    string InvoiceNumber,
    decimal Amount,
    Guid? ReversesAllocationId,
    bool IsReversed,
    string? Reason,
    Guid CreatedByUserId,
    DateTimeOffset CreatedAt);

public sealed record PaymentResponse(
    Guid PaymentId,
    string PaymentNumber,
    Guid CustomerId,
    string CustomerName,
    Guid PaymentMethodId,
    string MethodCode,
    string MethodName,
    string CurrencyCode,
    decimal Amount,
    decimal AllocatedAmount,
    decimal UnallocatedAmount,
    DateOnly PaymentDate,
    string? ReferenceNumber,
    string? Notes,
    bool IsAdvance,
    string Status,
    Guid ReceivedByUserId,
    string? ReceivedByName,
    Guid RecordedByUserId,
    DateTimeOffset RecordedAt,
    Guid? ReversedByUserId,
    DateTimeOffset? ReversedAt,
    string? ReversalReason,
    IReadOnlyList<PaymentAllocationResponse> Allocations);

public sealed record PaymentListItemResponse(
    Guid PaymentId,
    string PaymentNumber,
    Guid CustomerId,
    string CustomerName,
    string MethodName,
    decimal Amount,
    decimal AllocatedAmount,
    decimal UnallocatedAmount,
    DateOnly PaymentDate,
    string? ReferenceNumber,
    string Status,
    DateTimeOffset RecordedAt);

public sealed record PaymentPageResponse(
    IReadOnlyList<PaymentListItemResponse> Items, int Page, int PageSize, int TotalCount, int TotalPages, decimal TotalAmount);

public sealed record PaymentMethodResponse(
    Guid PaymentMethodId, string MethodCode, string MethodName, bool RequiresReference, bool IsSystem, bool IsActive, int SortOrder);

public sealed record CustomerBalanceResponse(
    Guid CustomerId,
    string CustomerCode,
    string CustomerName,
    string MobileNumber,
    int OpenInvoiceCount,
    decimal TotalInvoiced,
    decimal TotalPaid,
    decimal Outstanding,
    decimal OverdueAmount,
    decimal AdvanceBalance,
    decimal NetBalance,
    DateOnly? OldestDueDate,
    decimal CreditBalance);

public sealed record CustomerBalancePageResponse(
    IReadOnlyList<CustomerBalanceResponse> Items, int Page, int PageSize, int TotalCount, int TotalPages);

public sealed record CustomerPaymentSummaryResponse(
    CustomerBalanceResponse Balance,
    IReadOnlyList<InvoiceListItemResponse> OpenInvoices,
    IReadOnlyList<AgeingBucketResponse> Ageing,
    IReadOnlyList<PaymentListItemResponse> RecentPayments,
    IReadOnlyList<PaymentListItemResponse> AdvancePayments);

public sealed record InvoiceNumberingAuditResponse(
    Guid InvoiceNumberingAuditId, string Action, string? PeriodKey, JsonElement? PreviousValues, JsonElement NewValues,
    string Reason, Guid ChangedByUserId, string? ChangedByName, DateTimeOffset ChangedAt);

public sealed record InvoiceNumberingResponse(
    string Prefix,
    int MinimumDigits,
    string SuffixMode,
    string? CustomSuffix,
    string SuffixSeparator,
    int FinancialYearStartMonth,
    bool ResetEveryFinancialYear,
    long StartingNumber,
    string CurrentFinancialYear,
    string CurrentPeriodKey,
    long NextNumber,
    string NextInvoiceNumber,
    long? LastIssuedNumber,
    DateTimeOffset? UpdatedAt,
    IReadOnlyList<InvoiceNumberingAuditResponse> Audit);
