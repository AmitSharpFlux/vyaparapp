using Vyapar.Domain.Entities.Returns;

namespace Vyapar.Application.Returns;

public sealed record SalesReturnSearchCriteria(
    string? ReturnNumber,
    string? Customer,
    Guid? CustomerId,
    Guid? InvoiceId,
    Guid? OrderId,
    string? Status,
    DateOnly? FromDate,
    DateOnly? ToDate,
    int Page,
    int PageSize);

/// <summary>Quantity and amounts of an invoice line already taken by active (not rejected or cancelled) returns.</summary>
public sealed record ReturnedLineTotals(
    Guid InvoiceItemId, decimal Quantity, decimal TaxableAmount, decimal CgstAmount, decimal SgstAmount, decimal IgstAmount);

public interface ISalesReturnRepository
{
    /// <summary>Saves pending changes, turning database rule violations into business errors.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);

    Task<SalesReturn?> GetAsync(Guid salesReturnId, CancellationToken cancellationToken);
    Task LockAsync(Guid tenantId, Guid shopId, Guid salesReturnId, CancellationToken cancellationToken);
    Task<(List<SalesReturn> Items, int TotalCount, decimal TotalAmount)> SearchAsync(
        SalesReturnSearchCriteria criteria, CancellationToken cancellationToken);
    Task<List<ReturnedLineTotals>> GetReturnedTotalsAsync(Guid invoiceId, Guid? excludeSalesReturnId, CancellationToken cancellationToken);
    Task<bool> InvoiceHasActiveReturnsAsync(Guid invoiceId, CancellationToken cancellationToken);
    Task<List<SalesReturn>> GetInvoiceReturnsAsync(Guid invoiceId, CancellationToken cancellationToken);

    Task<CreditNote?> GetCreditNoteAsync(Guid creditNoteId, CancellationToken cancellationToken);
    Task<CreditNote?> GetCreditNoteForReturnAsync(Guid salesReturnId, CancellationToken cancellationToken);
    Task<List<CreditNote>> GetCreditNotesForInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken);

    Task<List<RefundTransaction>> GetRefundsAsync(Guid salesReturnId, CancellationToken cancellationToken);
    Task<decimal> GetInvoiceRefundTotalAsync(Guid invoiceId, CancellationToken cancellationToken);
    Task<List<ReplacementOrder>> GetReplacementsAsync(Guid salesReturnId, CancellationToken cancellationToken);
    Task<bool> OrderIsReplacementAsync(Guid orderId, CancellationToken cancellationToken);

    /// <summary>Serialises ledger writes for one customer in one shop until the transaction ends.</summary>
    Task LockCustomerCreditAsync(Guid tenantId, Guid shopId, Guid customerId, CancellationToken cancellationToken);
    Task<CustomerCreditTransaction?> GetLastCreditEntryAsync(Guid customerId, CancellationToken cancellationToken);
    Task<(List<CustomerCreditTransaction> Items, int TotalCount)> GetCreditHistoryAsync(
        Guid customerId, int page, int pageSize, CancellationToken cancellationToken);
    Task<List<CustomerCreditTransaction>> GetCreditEntriesForPaymentAsync(Guid paymentId, CancellationToken cancellationToken);

    void Add(SalesReturn salesReturn);
    void Add(SalesReturnItem item);
    void Remove(SalesReturnItem item);
    void Add(SalesReturnApproval approval);
    void Add(SalesReturnAttachment attachment);
    void Add(SalesReturnResolution resolution);
    void Add(SalesReturnStockDisposition disposition);
    void Add(CreditNote creditNote);
    void Add(CustomerCreditTransaction entry);
    void Add(RefundTransaction refund);
    void Add(ReplacementOrder replacement);
}

/// <summary>
/// Applies the stock outcome of a completed return. The application has no inventory module yet: the default
/// implementation records nothing and reports whether stock would have been tracked, so a future module can plug in
/// here without changing the return workflow.
/// </summary>
public interface IReturnInventoryGateway
{
    /// <summary>Returns the inventory status to store on the return (see <see cref="ReturnInventoryStatuses"/>).</summary>
    Task<string> ApplyAsync(SalesReturn salesReturn, bool inventoryEnabled, CancellationToken cancellationToken);
}
