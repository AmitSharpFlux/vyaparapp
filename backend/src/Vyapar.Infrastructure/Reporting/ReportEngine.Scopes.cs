using Microsoft.EntityFrameworkCore;
using Vyapar.Application.Reports;
using Vyapar.Domain.Entities.Billing;
using Vyapar.Domain.Entities.Orders;
using Vyapar.Domain.Entities.Returns;

namespace Vyapar.Infrastructure.Reporting;

/// <summary>Base queries, each confined to the report's tenant and shop.</summary>
public sealed partial class ReportEngine
{
    /// <summary>An invoice line with its invoice, for line-level (product, SKU, category, customer) sales.</summary>
    private sealed class SoldLine
    {
        public required InvoiceItem Item { get; init; }
        public required Invoice Invoice { get; init; }
    }

    private IQueryable<Invoice> ShopInvoices(ReportQuery q) =>
        db.Invoices.IgnoreQueryFilters().Where(x => x.TenantId == q.TenantId && x.ShopId == q.ShopId);

    /// <summary>Sales are issued (not cancelled) invoices dated in the range: the financial source of truth.</summary>
    private IQueryable<Invoice> IssuedInvoices(ReportQuery q, bool applyDates = true)
    {
        var query = ShopInvoices(q).Where(x => x.Status == InvoiceStatuses.Issued);
        if (applyDates && q.From is DateOnly from) query = query.Where(x => x.InvoiceDate >= from);
        if (applyDates && q.To is DateOnly to) query = query.Where(x => x.InvoiceDate <= to);
        if (q.CustomerId is Guid customerId) query = query.Where(x => x.CustomerId == customerId);
        if (q.CustomerTypeId is Guid typeId)
            query = query.Where(x => db.Customers.IgnoreQueryFilters().Any(c => c.CustomerId == x.CustomerId && c.CustomerTypeId == typeId));
        return query;
    }

    private IQueryable<SoldLine> SoldLines(ReportQuery q)
    {
        var lines =
            from item in db.InvoiceItems.IgnoreQueryFilters()
            where item.TenantId == q.TenantId && item.ShopId == q.ShopId
            join invoice in IssuedInvoices(q) on item.InvoiceId equals invoice.InvoiceId
            select new SoldLine { Item = item, Invoice = invoice };
        if (q.ProductId is Guid productId) lines = lines.Where(x => x.Item.ProductId == productId);
        if (q.ProductSkuId is Guid skuId) lines = lines.Where(x => x.Item.ProductSkuId == skuId);
        if (q.CategoryId is Guid categoryId)
            lines = lines.Where(x => db.Products.IgnoreQueryFilters().Any(p => p.ProductId == x.Item.ProductId && p.ProductCategoryId == categoryId));
        return lines;
    }

    /// <summary>Orders created in the range (order dates are instants; the range is the shop's local days).</summary>
    private IQueryable<Order> ShopOrders(ReportQuery q, bool applyDates = true)
    {
        var query = db.Orders.IgnoreQueryFilters().Where(x => x.TenantId == q.TenantId && x.ShopId == q.ShopId);
        if (applyDates && q.FromUtc is DateTimeOffset from) query = query.Where(x => x.CreatedAt >= from);
        if (applyDates && q.ToUtc is DateTimeOffset to) query = query.Where(x => x.CreatedAt < to);
        if (q.CustomerId is Guid customerId) query = query.Where(x => x.CustomerId == customerId);
        if (q.BulkOnly == true) query = query.Where(x => x.IsBulkOrder);
        return query;
    }

    /// <summary>Recorded (not reversed) payments dated in the range.</summary>
    private IQueryable<Payment> RecordedPayments(ReportQuery q)
    {
        var query = db.Payments.IgnoreQueryFilters()
            .Where(x => x.TenantId == q.TenantId && x.ShopId == q.ShopId && x.Status == PaymentStatuses.Recorded);
        if (q.From is DateOnly from) query = query.Where(x => x.PaymentDate >= from);
        if (q.To is DateOnly to) query = query.Where(x => x.PaymentDate <= to);
        if (q.CustomerId is Guid customerId) query = query.Where(x => x.CustomerId == customerId);
        return query;
    }

    private IQueryable<SalesReturn> ShopReturns(ReportQuery q)
    {
        var query = db.SalesReturns.IgnoreQueryFilters().Where(x => x.TenantId == q.TenantId && x.ShopId == q.ShopId);
        if (q.From is DateOnly from) query = query.Where(x => x.ReturnDate >= from);
        if (q.To is DateOnly to) query = query.Where(x => x.ReturnDate <= to);
        if (q.CustomerId is Guid customerId) query = query.Where(x => x.CustomerId == customerId);
        return query;
    }

    /// <summary>Returns that stand (approved or completed); drafts, pending, rejected and cancelled returns are excluded.</summary>
    private IQueryable<SalesReturn> AcceptedReturns(ReportQuery q) =>
        ShopReturns(q).Where(x => x.Status == SalesReturnStatuses.Approved || x.Status == SalesReturnStatuses.Completed);
}
