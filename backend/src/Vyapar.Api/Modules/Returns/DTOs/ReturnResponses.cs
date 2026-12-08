using System.Text.Json;

namespace Vyapar.Api.Modules.Returns.DTOs;

public sealed record SalesReturnListItemResponse(
    Guid SalesReturnId,
    string ReturnNumber,
    string Status,
    DateOnly ReturnDate,
    string ReasonCode,
    Guid CustomerId,
    string CustomerName,
    Guid InvoiceId,
    string InvoiceNumber,
    Guid OrderId,
    decimal TotalAmount,
    decimal ResolvedAmount,
    DateTimeOffset CreatedAt);

public sealed record SalesReturnPageResponse(
    IReadOnlyList<SalesReturnListItemResponse> Items, int Page, int PageSize, int TotalCount, int TotalPages, decimal TotalAmount);

public sealed record SalesReturnItemResponse(
    Guid SalesReturnItemId,
    Guid InvoiceItemId,
    Guid OrderItemId,
    Guid ProductId,
    Guid ProductSkuId,
    string ProductName,
    string SkuCode,
    string UnitName,
    string? HsnSacCode,
    decimal InvoicedQuantity,
    decimal Quantity,
    decimal UnitPrice,
    decimal TaxableAmount,
    decimal GstRate,
    bool IsTaxExempt,
    decimal CgstAmount,
    decimal SgstAmount,
    decimal IgstAmount,
    decimal TaxAmount,
    decimal TotalAmount,
    string ReportedCondition,
    string? Remarks,
    decimal DisposedQuantity);

public sealed record SalesReturnHistoryResponse(
    Guid SalesReturnApprovalId, string Action, string? PreviousStatus, string NewStatus, string? Remark,
    Guid ActedByUserId, string? ActedByName, DateTimeOffset ActedAt);

public sealed record SalesReturnAttachmentResponse(
    Guid SalesReturnAttachmentId, string FileName, string ContentType, long SizeBytes, Guid UploadedByUserId, DateTimeOffset UploadedAt);

public sealed record SalesReturnResolutionResponse(
    Guid SalesReturnResolutionId, string ResolutionType, decimal Amount, Guid? RefundTransactionId,
    Guid? CustomerCreditTransactionId, Guid? ReplacementOrderId, string? Remarks, Guid CreatedByUserId, DateTimeOffset CreatedAt);

public sealed record StockDispositionResponse(
    Guid SalesReturnStockDispositionId, Guid SalesReturnItemId, string Condition, decimal Quantity, bool Restockable,
    string StockBucket, string? Location, string? Notes, Guid RecordedByUserId, DateTimeOffset RecordedAt);

public sealed record RefundResponse(
    Guid RefundTransactionId, string RefundNumber, Guid SalesReturnId, Guid CreditNoteId, Guid InvoiceId, Guid CustomerId,
    Guid? OriginalPaymentId, Guid PaymentMethodId, string MethodCode, string MethodName, decimal Amount, DateOnly RefundDate,
    string? ReferenceNumber, string? Remarks, Guid CreatedByUserId, DateTimeOffset CreatedAt);

public sealed record ReplacementResponse(
    Guid ReplacementOrderId, Guid SalesReturnId, Guid OrderId, string OrderNumber, decimal ReplacementValue,
    decimal AppliedReturnAmount, decimal PriceDifference, Guid? CustomerCreditTransactionId, string? Remarks,
    Guid CreatedByUserId, DateTimeOffset CreatedAt);

public sealed record CreditNoteSummaryResponse(
    Guid CreditNoteId, string CreditNoteNumber, DateOnly CreditNoteDate, string GstTreatment, decimal TaxableAmount,
    decimal TaxAmount, decimal TotalAmount);

public sealed record SalesReturnResponse(
    Guid SalesReturnId,
    string ReturnNumber,
    string Status,
    DateOnly ReturnDate,
    string ReasonCode,
    string? Remarks,
    string GstTreatment,
    Guid CustomerId,
    string CustomerName,
    Guid InvoiceId,
    string InvoiceNumber,
    DateOnly InvoiceDate,
    string InvoiceStatus,
    decimal InvoiceGrandTotal,
    decimal InvoiceAmountPaid,
    Guid OrderId,
    string OrderNumber,
    decimal TaxableAmount,
    decimal CgstAmount,
    decimal SgstAmount,
    decimal IgstAmount,
    decimal TaxAmount,
    decimal TotalAmount,
    decimal ResolvedAmount,
    decimal UnresolvedAmount,
    decimal RefundableAmount,
    string? InventoryStatus,
    bool DispositionComplete,
    Guid CreatedByUserId,
    string? CreatedByName,
    DateTimeOffset CreatedAt,
    DateTimeOffset? SubmittedAt,
    Guid? ApprovedByUserId,
    string? ApprovedByName,
    DateTimeOffset? ApprovedAt,
    Guid? RejectedByUserId,
    DateTimeOffset? RejectedAt,
    string? RejectionReason,
    Guid? CompletedByUserId,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? CancelledAt,
    string? CancellationReason,
    IReadOnlyList<SalesReturnItemResponse> Items,
    IReadOnlyList<SalesReturnHistoryResponse> History,
    IReadOnlyList<SalesReturnAttachmentResponse> Attachments,
    IReadOnlyList<SalesReturnResolutionResponse> Resolutions,
    IReadOnlyList<StockDispositionResponse> Dispositions,
    CreditNoteSummaryResponse? CreditNote,
    IReadOnlyList<RefundResponse> Refunds,
    IReadOnlyList<ReplacementResponse> Replacements,
    IReadOnlyList<string> AllowedActions);

/// <summary>An invoice line and how much of it can still be returned.</summary>
public sealed record ReturnableLineResponse(
    Guid InvoiceItemId,
    int LineNumber,
    Guid ProductSkuId,
    string ProductName,
    string SkuCode,
    string UnitName,
    string? HsnSacCode,
    decimal InvoicedQuantity,
    decimal ReturnedQuantity,
    decimal ReturnableQuantity,
    decimal UnitPrice,
    decimal GstRate,
    decimal LineTotal);

public sealed record ReturnableInvoiceResponse(
    Guid InvoiceId, string InvoiceNumber, DateOnly InvoiceDate, string InvoiceStatus, Guid CustomerId, string CustomerName,
    Guid OrderId, string OrderNumber, decimal GrandTotal, decimal AmountPaid, IReadOnlyList<ReturnableLineResponse> Lines);

public sealed record CreditNoteItemResponse(
    Guid CreditNoteItemId, int LineNumber, Guid InvoiceItemId, string ProductName, string SkuCode, string UnitName,
    string? HsnSacCode, decimal Quantity, decimal UnitPrice, decimal TaxableAmount, decimal GstRate, bool IsTaxExempt,
    decimal CgstAmount, decimal SgstAmount, decimal IgstAmount, decimal TaxAmount, decimal TotalAmount, JsonElement? TaxSnapshot);

public sealed record CreditNoteResponse(
    Guid CreditNoteId,
    string CreditNoteNumber,
    string FinancialYear,
    DateOnly CreditNoteDate,
    Guid SalesReturnId,
    string ReturnNumber,
    Guid InvoiceId,
    string InvoiceNumber,
    DateOnly InvoiceDate,
    Guid CustomerId,
    string Reason,
    string GstTreatment,
    string? PlaceOfSupplyState,
    string CurrencyCode,
    JsonElement Shop,
    JsonElement Customer,
    decimal TaxableAmount,
    decimal CgstAmount,
    decimal SgstAmount,
    decimal IgstAmount,
    decimal TaxAmount,
    decimal TotalAmount,
    string AmountInWords,
    Guid CreatedByUserId,
    DateTimeOffset CreatedAt,
    IReadOnlyList<CreditNoteItemResponse> Items);

public sealed record CustomerCreditEntryResponse(
    Guid CustomerCreditTransactionId, long EntryNumber, string TransactionType, decimal Amount, decimal BalanceAfter,
    Guid? SalesReturnId, Guid? CreditNoteId, Guid? InvoiceId, Guid? PaymentId, Guid? ReplacementOrderId, string? Remarks,
    Guid CreatedByUserId, string? CreatedByName, DateTimeOffset CreatedAt);

public sealed record CustomerCreditResponse(
    Guid CustomerId, string CustomerName, decimal Balance, decimal TotalIssued, decimal TotalApplied,
    IReadOnlyList<CustomerCreditEntryResponse> Entries, int Page, int PageSize, int TotalCount, int TotalPages);

public sealed record ApplyCustomerCreditResponse(
    Guid PaymentId, string PaymentNumber, Guid InvoiceId, string InvoiceNumber, decimal Amount, decimal BalanceAfter,
    decimal InvoiceOutstanding);
