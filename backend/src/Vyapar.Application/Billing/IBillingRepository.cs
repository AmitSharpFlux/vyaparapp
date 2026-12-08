using Vyapar.Domain.Entities.Billing;
using Vyapar.Domain.Entities.Customers;
using Vyapar.Domain.Entities.Shops;

namespace Vyapar.Application.Billing;

/// <summary>Quantity already billed on issued (not cancelled) invoices.</summary>
public sealed record InvoicedQuantity(Guid OrderItemId, Guid? OrderFulfillmentItemId, decimal Quantity);

public sealed record InvoiceSearchCriteria(
    string? InvoiceNumber,
    string? Customer,
    Guid? CustomerId,
    Guid? OrderId,
    DateOnly? InvoiceDateFrom,
    DateOnly? InvoiceDateTo,
    DateOnly? DueDateFrom,
    DateOnly? DueDateTo,
    string? PaymentStatus,
    bool OpenOnly,
    DateOnly Today,
    int Page,
    int PageSize,
    string SortBy = "invoice_date");

public sealed record InvoiceTotals(int Count, decimal GrandTotal, decimal AmountPaid, decimal OutstandingAmount);

public sealed record PaymentSearchCriteria(
    Guid? CustomerId,
    string? Customer,
    Guid? InvoiceId,
    Guid? PaymentMethodId,
    string? Status,
    DateOnly? FromDate,
    DateOnly? ToDate,
    bool? HasUnallocated,
    int Page,
    int PageSize);

public sealed record PaymentListData(Payment Payment, string CustomerName);

public sealed record CustomerBalanceData(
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
    DateOnly? OldestDueDate,
    decimal CreditBalance = 0);

public interface IBillingTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken);
}

public interface IBillingRepository
{
    Task<IBillingTransaction> BeginTransactionAsync(CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);

    // Parties
    Task<Shop?> GetShopWithSettingsAsync(Guid shopId, CancellationToken cancellationToken);
    Task<Customer?> GetCustomerAsync(Guid customerId, CancellationToken cancellationToken);
    Task<CustomerCreditSetting?> GetCustomerCreditAsync(Guid customerId, CancellationToken cancellationToken);
    Task<bool> CustomerBelongsToShopAsync(Guid customerId, Guid shopId, CancellationToken cancellationToken);
    Task<bool> TenantMemberIsActiveAsync(Guid userId, CancellationToken cancellationToken);
    Task<Dictionary<Guid, string>> GetUserNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);

    // Numbering
    Task<InvoiceNumberSetting?> GetNumberSettingAsync(Guid shopId, CancellationToken cancellationToken);
    Task LockNumberSettingAsync(Guid tenantId, Guid shopId, CancellationToken cancellationToken);
    /// <summary>Takes a shared lock: invoices may be numbered concurrently, but not while the format is being changed.</summary>
    Task ShareLockNumberSettingAsync(Guid tenantId, Guid shopId, CancellationToken cancellationToken);
    /// <summary>Creates the default numbering row if the shop has none; safe when called concurrently.</summary>
    Task EnsureNumberSettingAsync(Guid tenantId, Guid shopId, string prefix, DateTimeOffset now, CancellationToken cancellationToken);
    Task<long> NextSequenceValueAsync(
        Guid tenantId, Guid shopId, string documentType, string periodKey, long startingNumber, CancellationToken cancellationToken);
    Task<long?> GetSequenceLastValueAsync(Guid shopId, string documentType, string periodKey, CancellationToken cancellationToken);
    Task SetSequenceLastValueAsync(
        Guid tenantId, Guid shopId, string documentType, string periodKey, long lastValue, CancellationToken cancellationToken);
    Task<long?> HighestIssuedSequenceNumberAsync(Guid shopId, string periodKey, CancellationToken cancellationToken);
    Task<List<InvoiceNumberingAudit>> GetNumberingAuditAsync(Guid shopId, int take, CancellationToken cancellationToken);
    void Add(InvoiceNumberSetting setting);
    void Add(InvoiceNumberingAudit audit);

    // Invoices
    Task<List<InvoicedQuantity>> GetInvoicedQuantitiesAsync(Guid orderId, CancellationToken cancellationToken);
    Task<Invoice?> GetInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken);
    Task LockInvoicesAsync(Guid tenantId, Guid shopId, IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken);
    Task<List<Invoice>> GetOrderInvoicesAsync(Guid orderId, CancellationToken cancellationToken);
    Task<List<Invoice>> GetInvoicesAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken);
    Task<(List<Invoice> Items, InvoiceTotals Totals)> SearchInvoicesAsync(InvoiceSearchCriteria criteria, CancellationToken cancellationToken);
    Task<List<(DateOnly DueDate, decimal Outstanding)>> GetOpenInvoiceDueAmountsAsync(
        Guid? customerId, string? customer, CancellationToken cancellationToken);
    void Add(Invoice invoice);
    void Add(InvoiceStatusHistory history);

    // Payment methods
    Task EnsureDefaultPaymentMethodsAsync(Guid tenantId, Guid shopId, CancellationToken cancellationToken);
    Task<List<PaymentMethod>> GetPaymentMethodsAsync(Guid shopId, CancellationToken cancellationToken);
    Task<PaymentMethod?> GetPaymentMethodAsync(Guid paymentMethodId, CancellationToken cancellationToken);
    Task<PaymentMethod?> GetPaymentMethodByCodeAsync(string methodCode, CancellationToken cancellationToken);
    void Add(PaymentMethod method);

    // Payments
    Task<Payment?> GetPaymentAsync(Guid paymentId, CancellationToken cancellationToken);
    Task LockPaymentAsync(Guid tenantId, Guid shopId, Guid paymentId, CancellationToken cancellationToken);
    Task<(List<PaymentListData> Items, int TotalCount, decimal TotalAmount)> SearchPaymentsAsync(
        PaymentSearchCriteria criteria, CancellationToken cancellationToken);
    Task<List<(PaymentAllocation Allocation, Payment Payment)>> GetInvoiceAllocationsAsync(
        Guid invoiceId, CancellationToken cancellationToken);
    void Add(Payment payment);
    void Add(PaymentAllocation allocation);

    // Receivables
    Task<CustomerBalanceData?> GetCustomerBalanceAsync(Guid shopId, Guid customerId, DateOnly today, CancellationToken cancellationToken);
    Task<(List<CustomerBalanceData> Items, int TotalCount)> SearchCustomerBalancesAsync(
        Guid shopId, string? customer, bool outstandingOnly, DateOnly today, int page, int pageSize, CancellationToken cancellationToken);
}
