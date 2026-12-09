using Microsoft.EntityFrameworkCore;
using Vyapar.Application.Billing;
using Vyapar.Domain.Entities.Billing;

namespace Vyapar.Infrastructure.Persistence.Repositories.Billing;

/// <summary>
/// Customer balances of one shop: invoiced, paid, outstanding and overdue from issued invoices, advance from
/// unallocated recorded payments, and the customer-credit ledger's running balance. Shared by the receivables
/// screens and the reports so both use one definition. The shop is named explicitly (query filters are bypassed);
/// row-level security still limits the connection to the current tenant.
/// </summary>
public static class CustomerBalanceQuery
{
    // Projected with an object initializer (not a constructor) so that EF can still filter and sort on the members.
    // Each aggregate is an inline correlated subquery; EF cannot project a 'let'-bound IQueryable.
    public sealed class Row
    {
        public Guid CustomerId { get; init; }
        public string CustomerCode { get; init; } = string.Empty;
        public string CustomerName { get; init; } = string.Empty;
        public string MobileNumber { get; init; } = string.Empty;
        public int OpenInvoiceCount { get; init; }
        public decimal TotalInvoiced { get; init; }
        public decimal TotalPaid { get; init; }
        public decimal Outstanding { get; init; }
        public decimal OverdueAmount { get; init; }
        public decimal AdvanceBalance { get; init; }
        public DateOnly? OldestDueDate { get; init; }
        public decimal CreditBalance { get; init; }

        public CustomerBalanceData ToData() => new(CustomerId, CustomerCode, CustomerName, MobileNumber, OpenInvoiceCount,
            TotalInvoiced, TotalPaid, Outstanding, OverdueAmount, AdvanceBalance, OldestDueDate, CreditBalance);
    }

    public static IQueryable<Row> Build(VyaparDbContext db, Guid shopId, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(db);
        return
            from mapping in db.CustomerShopMappings.IgnoreQueryFilters()
            where mapping.ShopId == shopId
            join customer in db.Customers.IgnoreQueryFilters()
                on new { mapping.TenantId, mapping.CustomerId } equals new { customer.TenantId, customer.CustomerId }
            select new Row
            {
                CustomerId = customer.CustomerId,
                CustomerCode = customer.CustomerCode,
                CustomerName = customer.CustomerName,
                MobileNumber = customer.MobileNumber,
                OpenInvoiceCount = db.Invoices.IgnoreQueryFilters().Where(i => i.TenantId == mapping.TenantId && i.ShopId == shopId && i.CustomerId == customer.CustomerId && i.Status == InvoiceStatuses.Issued).Count(i => i.OutstandingAmount > 0),
                TotalInvoiced = db.Invoices.IgnoreQueryFilters().Where(i => i.TenantId == mapping.TenantId && i.ShopId == shopId && i.CustomerId == customer.CustomerId && i.Status == InvoiceStatuses.Issued).Sum(i => (decimal?)i.GrandTotal) ?? 0,
                TotalPaid = db.Invoices.IgnoreQueryFilters().Where(i => i.TenantId == mapping.TenantId && i.ShopId == shopId && i.CustomerId == customer.CustomerId && i.Status == InvoiceStatuses.Issued).Sum(i => (decimal?)i.AmountPaid) ?? 0,
                Outstanding = db.Invoices.IgnoreQueryFilters().Where(i => i.TenantId == mapping.TenantId && i.ShopId == shopId && i.CustomerId == customer.CustomerId && i.Status == InvoiceStatuses.Issued).Sum(i => (decimal?)i.OutstandingAmount) ?? 0,
                OverdueAmount = db.Invoices.IgnoreQueryFilters().Where(i => i.TenantId == mapping.TenantId && i.ShopId == shopId && i.CustomerId == customer.CustomerId && i.Status == InvoiceStatuses.Issued)
                    .Where(i => i.OutstandingAmount > 0 && i.DueDate < today).Sum(i => (decimal?)i.OutstandingAmount) ?? 0,
                AdvanceBalance = db.Payments.IgnoreQueryFilters()
                    .Where(p => p.TenantId == mapping.TenantId && p.ShopId == shopId && p.CustomerId == customer.CustomerId && p.Status == PaymentStatuses.Recorded)
                    .Sum(p => (decimal?)p.UnallocatedAmount) ?? 0,
                OldestDueDate = db.Invoices.IgnoreQueryFilters().Where(i => i.TenantId == mapping.TenantId && i.ShopId == shopId && i.CustomerId == customer.CustomerId && i.Status == InvoiceStatuses.Issued)
                    .Where(i => i.OutstandingAmount > 0).Min(i => (DateOnly?)i.DueDate),
                // The ledger's running balance: the newest entry for the customer in this shop.
                CreditBalance = db.CustomerCreditTransactions.IgnoreQueryFilters()
                    .Where(c => c.TenantId == mapping.TenantId && c.CustomerId == customer.CustomerId && c.ShopId == shopId)
                    .OrderByDescending(c => c.EntryNumber).Select(c => (decimal?)c.BalanceAfter).FirstOrDefault() ?? 0,
            };
    }
}
