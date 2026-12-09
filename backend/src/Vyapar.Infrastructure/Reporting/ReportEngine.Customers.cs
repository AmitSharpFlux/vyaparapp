using Microsoft.EntityFrameworkCore;
using Vyapar.Application.Reports;
using Vyapar.Domain.Entities.Billing;
using Vyapar.Domain.Entities.Returns;

namespace Vyapar.Infrastructure.Reporting;

/// <summary>
/// A shop's customers are those linked to it (customer_shop_mappings). New = linked during the period; active = at
/// least one issued invoice in the period. Purchases are issued invoice totals.
/// </summary>
public sealed partial class ReportEngine
{
    public sealed class CustomerRow
    {
        public Guid CustomerId { get; init; }
        public string CustomerCode { get; init; } = string.Empty;
        public string CustomerName { get; init; } = string.Empty;
        public string CustomerType { get; init; } = string.Empty;
        public string MobileNumber { get; init; } = string.Empty;
        public string City { get; init; } = string.Empty;
        public bool IsActive { get; init; }
        public DateTimeOffset JoinedAt { get; init; }
        public int Invoices { get; init; }
        public decimal Purchases { get; init; }
        public DateOnly? LastInvoiceDate { get; init; }
    }

    public sealed class CustomerCreditRow
    {
        public Guid CustomerId { get; init; }
        public string? CustomerName { get; init; }
        public decimal Issued { get; init; }
        public decimal Applied { get; init; }
        public decimal Restored { get; init; }
        public decimal Balance { get; init; }
        public DateTimeOffset LastEntryAt { get; init; }
    }

    private void RegisterCustomers()
    {
        Add("customers.list", ReportAreas.Customers, "Customers",
            "The shop's customers with purchases in the period. Segment: all, new (joined in the period), active (bought in the period) or inactive.",
            [F.Dates, F.CustomerType, F.Segment], ReportDefaultRanges.Month, "purchases", true, null,
            [Text("customerName", "Customer"), Text("customerCode", "Code"), Text("customerType", "Type"), Text("mobileNumber", "Mobile"),
             Text("city", "City"), Stamp("joinedAt", "Joined"), Count("invoices", "Invoices"), Money("purchases", "Purchases"),
             Date("lastInvoiceDate", "Last invoice")],
            (info, q, ct) => Table(info, q, Customers(q), ct));

        Add("customers.top", ReportAreas.Customers, "Top customers by sales",
            "Customers ranked by invoiced value in the period.",
            [F.Dates, F.CustomerType, F.Product, F.Category], ReportDefaultRanges.Month, "total", true, Bar("customerName", "total"),
            [Text("customerName", "Customer"), Text("customerType", "Customer type"), .. LineMoney()],
            (info, q, ct) => Table(info, q, SalesByCustomer(q), ct), LineNote);

        Add("customers.purchase_history", ReportAreas.Customers, "Customer purchase history",
            "Every issued invoice of one customer with paid and outstanding amounts.",
            [F.Dates, F.Customer, F.Status], ReportDefaultRanges.All, "invoiceDate", true, Line("invoiceDate", "total"),
            InvoiceStatusColumns(), (info, q, ct) => Table(info, q, InvoicesByStatus(q), ct));

        Add("customers.outstanding", ReportAreas.Customers, "Outstanding balance by customer",
            "Open balance per customer today.", [F.Customer], ReportDefaultRanges.None, "outstanding", true,
            Bar("customerName", "outstanding"), OutstandingColumns(), (info, q, ct) => Table(info, q, Outstanding(q), ct),
            "Net balance = outstanding − advance − customer credit.");

        Add("customers.credit", ReportAreas.Customers, "Customer credit balances",
            "Return credit issued, applied to invoices and restored per customer, with the current balance.",
            [F.Customer], ReportDefaultRanges.None, "balance", true, Bar("customerName", "balance"),
            [Text("customerName", "Customer"), Money("issued", "Issued"), Money("applied", "Applied"), Money("restored", "Restored"),
             Money("balance", "Balance"), Stamp("lastEntryAt", "Last entry")],
            (info, q, ct) => Table(info, q, CustomerCredit(q), ct));
    }

    private IQueryable<CustomerRow> Customers(ReportQuery q)
    {
        var inPeriod = IssuedInvoices(q);
        var everIssued = IssuedInvoices(q, applyDates: false);
        var rows =
            from mapping in db.CustomerShopMappings.IgnoreQueryFilters()
            where mapping.TenantId == q.TenantId && mapping.ShopId == q.ShopId
            join customer in db.Customers.IgnoreQueryFilters() on mapping.CustomerId equals customer.CustomerId
            join type in db.CustomerTypes.IgnoreQueryFilters() on customer.CustomerTypeId equals type.CustomerTypeId
            select new CustomerRow
            {
                CustomerId = customer.CustomerId,
                CustomerCode = customer.CustomerCode,
                CustomerName = customer.CustomerName,
                CustomerType = type.TypeName,
                MobileNumber = customer.MobileNumber,
                City = customer.City,
                IsActive = customer.IsActive,
                JoinedAt = mapping.CreatedAt,
                Invoices = inPeriod.Count(i => i.CustomerId == customer.CustomerId),
                Purchases = inPeriod.Where(i => i.CustomerId == customer.CustomerId).Sum(i => (decimal?)i.GrandTotal) ?? 0,
                LastInvoiceDate = everIssued.Where(i => i.CustomerId == customer.CustomerId).Max(i => (DateOnly?)i.InvoiceDate),
            };
        if (q.CustomerTypeId is Guid typeId)
            rows = rows.Where(x => db.Customers.IgnoreQueryFilters().Any(c => c.CustomerId == x.CustomerId && c.CustomerTypeId == typeId));
        return q.Segment switch
        {
            "new" => rows.Where(x => (q.FromUtc == null || x.JoinedAt >= q.FromUtc) && (q.ToUtc == null || x.JoinedAt < q.ToUtc)),
            "active" => rows.Where(x => x.Invoices > 0),
            "inactive" => rows.Where(x => x.Invoices == 0),
            _ => rows,
        };
    }

    private IQueryable<CustomerCreditRow> CustomerCredit(ReportQuery q)
    {
        var entries = db.CustomerCreditTransactions.IgnoreQueryFilters().Where(x => x.TenantId == q.TenantId && x.ShopId == q.ShopId);
        if (q.CustomerId is Guid customerId) entries = entries.Where(x => x.CustomerId == customerId);
        return entries.GroupBy(x => x.CustomerId).Select(g => new CustomerCreditRow
        {
            CustomerId = g.Key,
            CustomerName = db.Customers.IgnoreQueryFilters().Where(cn => cn.CustomerId == g.Key).Select(cn => cn.CustomerName).FirstOrDefault(),
            Issued = g.Where(x => x.TransactionType == CustomerCreditTransactionTypes.Issued).Sum(x => x.Amount),
            Applied = -g.Where(x => x.TransactionType == CustomerCreditTransactionTypes.Applied).Sum(x => x.Amount),
            Restored = g.Where(x => x.TransactionType == CustomerCreditTransactionTypes.Restored).Sum(x => x.Amount),
            Balance = db.CustomerCreditTransactions.IgnoreQueryFilters()
                .Where(c => c.TenantId == q.TenantId && c.ShopId == q.ShopId && c.CustomerId == g.Key)
                .OrderByDescending(c => c.EntryNumber).Select(c => c.BalanceAfter).FirstOrDefault(),
            LastEntryAt = g.Max(x => x.CreatedAt),
        });
    }
}
