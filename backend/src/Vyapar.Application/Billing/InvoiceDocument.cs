namespace Vyapar.Application.Billing;

/// <summary>Everything printed on an invoice PDF, taken from the stored invoice snapshots only.</summary>
public sealed record InvoiceDocument(
    string InvoiceNumber,
    DateOnly InvoiceDate,
    DateOnly DueDate,
    string? PaymentTerms,
    string OrderNumber,
    string CurrencyCode,
    string? PlaceOfSupplyState,
    bool IsCancelled,
    string? CancellationReason,
    InvoicePartyDocument Seller,
    InvoicePartyDocument Buyer,
    string? DeliveryAddress,
    byte[]? Logo,
    IReadOnlyList<InvoiceLineDocument> Lines,
    IReadOnlyList<InvoiceTaxSummaryDocument> TaxSummary,
    IReadOnlyList<InvoiceAdjustmentDocument> Adjustments,
    decimal Subtotal,
    decimal DiscountAmount,
    decimal TaxableAmount,
    decimal CgstAmount,
    decimal SgstAmount,
    decimal IgstAmount,
    decimal TaxAmount,
    decimal GrandTotal,
    decimal AmountPaid,
    decimal OutstandingAmount,
    string PaymentStatusLabel,
    string AmountInWords,
    IReadOnlyList<InvoicePaymentDocument> Payments,
    string? PaymentInstructions,
    string? Notes,
    string? TermsAndConditions,
    string? FooterText,
    DateTimeOffset GeneratedAt,
    InvoiceCreditNoteDocument? CreditNote = null);

/// <summary>
/// Present when the document is a credit note: the renderer prints it as "CREDIT NOTE" against the original invoice,
/// with the credited totals and no payment or balance rows. The invoice fields then hold the credit note's own number and date.
/// </summary>
public sealed record InvoiceCreditNoteDocument(
    string ReferenceInvoiceNumber,
    DateOnly ReferenceInvoiceDate,
    string ReturnNumber,
    string Reason,
    bool TaxReversed);

public sealed record InvoicePartyDocument(
    string Name,
    string? LegalName,
    IReadOnlyList<string> AddressLines,
    string? Gstin,
    string? Pan,
    string? Phone,
    string? Email,
    string? State,
    string? Code);

public sealed record InvoiceLineDocument(
    int LineNumber,
    string Description,
    string? Details,
    string? HsnSacCode,
    decimal Quantity,
    string Unit,
    decimal UnitPrice,
    decimal DiscountAmount,
    decimal TaxableAmount,
    decimal GstRate,
    decimal TaxAmount,
    decimal LineTotal);

public sealed record InvoiceTaxSummaryDocument(
    string? HsnSacCode,
    decimal GstRate,
    decimal TaxableAmount,
    decimal CgstAmount,
    decimal SgstAmount,
    decimal IgstAmount,
    decimal TaxAmount);

public sealed record InvoiceAdjustmentDocument(string Description, decimal Amount);

public sealed record InvoicePaymentDocument(
    DateOnly PaymentDate, string PaymentNumber, string Method, string? Reference, decimal Amount);

public interface IInvoicePdfRenderer
{
    /// <summary>Renders a print-ready A4 PDF. Pure: no I/O, no database access.</summary>
    byte[] Render(InvoiceDocument document);
}
