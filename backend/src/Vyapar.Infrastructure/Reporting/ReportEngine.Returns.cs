using Microsoft.EntityFrameworkCore;
using Vyapar.Application.Reports;
using Vyapar.Domain.Entities.Returns;

namespace Vyapar.Infrastructure.Reporting;

/// <summary>
/// Returns by status cover every return dated in the period. Product, customer and reason figures count only
/// returns that stand (approved or completed). Refunds, credit issued, replacements and credit notes come from their
/// own records, dated when they were made.
/// </summary>
public sealed partial class ReportEngine
{
    public sealed class ReturnStatusRow
    {
        public string Status { get; init; } = string.Empty;
        public int Returns { get; init; }
        public decimal Taxable { get; init; }
        public decimal Gst { get; init; }
        public decimal Total { get; init; }
        public decimal Resolved { get; init; }
    }

    public sealed class ReturnGroupRow
    {
        public Guid? ProductSkuId { get; init; }
        public string? SkuCode { get; init; }
        public string? ProductName { get; init; }
        public string? UnitName { get; init; }
        public Guid? CustomerId { get; init; }
        public string? CustomerName { get; init; }
        public string? ReasonCode { get; init; }
        public int Returns { get; init; }
        public decimal Quantity { get; init; }
        public decimal Taxable { get; init; }
        public decimal Gst { get; init; }
        public decimal Total { get; init; }
        public decimal Resolved { get; init; }
    }

    public sealed class RefundRow
    {
        public string RefundNumber { get; init; } = string.Empty;
        public DateOnly RefundDate { get; init; }
        public string? ReturnNumber { get; init; }
        public string? CustomerName { get; init; }
        public string MethodName { get; init; } = string.Empty;
        public string? ReferenceNumber { get; init; }
        public decimal Amount { get; init; }
    }

    public sealed class CreditIssuedRow
    {
        public DateTimeOffset CreatedAt { get; init; }
        public string? CustomerName { get; init; }
        public string? ReturnNumber { get; init; }
        public decimal Amount { get; init; }
        public decimal BalanceAfter { get; init; }
        public string? Remarks { get; init; }
    }

    public sealed class ReplacementRow
    {
        public DateTimeOffset CreatedAt { get; init; }
        public string? ReturnNumber { get; init; }
        public string OrderNumber { get; init; } = string.Empty;
        public string? CustomerName { get; init; }
        public string? OrderStatus { get; init; }
        public decimal Quantity { get; init; }
        public decimal ReplacementValue { get; init; }
        public decimal AppliedReturnAmount { get; init; }
        public decimal PriceDifference { get; init; }
    }

    public sealed class CreditNoteRow
    {
        public Guid CreditNoteId { get; init; }
        public string CreditNoteNumber { get; init; } = string.Empty;
        public DateOnly CreditNoteDate { get; init; }
        public string InvoiceNumber { get; init; } = string.Empty;
        public string ReturnNumber { get; init; } = string.Empty;
        public string? CustomerName { get; init; }
        public string GstTreatment { get; init; } = string.Empty;
        public decimal Taxable { get; init; }
        public decimal Gst { get; init; }
        public decimal Total { get; init; }
    }

    private static ReportColumn[] ReturnMoney() =>
        [Count("returns", "Returns"), Qty("quantity", "Quantity"), Money("taxable", "Taxable amount"), Money("gst", "GST"),
         Money("total", "Return value"), Money("resolved", "Settled")];

    private void RegisterReturns()
    {
        Add("returns.status", ReportAreas.Returns, "Returns by status", "Every return dated in the period, per status.",
            [F.Dates, F.Customer], ReportDefaultRanges.Month, "returns", true, Pie("status", "returns"),
            [Status("status", "Status"), Count("returns", "Returns"), Money("taxable", "Taxable amount"), Money("gst", "GST"),
             Money("total", "Return value"), Money("resolved", "Settled")],
            (info, q, ct) => Table(info, q, ReturnsByStatus(q), ct));

        Add("returns.product", ReportAreas.Returns, "Returns by product", "Approved and completed returns per SKU.",
            [F.Dates, F.Customer, F.Product, F.Sku], ReportDefaultRanges.Month, "quantity", true, Bar("skuCode", "quantity"),
            [Text("skuCode", "SKU"), Text("productName", "Product"), Text("unitName", "Unit"), Count("returns", "Returns"),
             Qty("quantity", "Quantity"), Money("taxable", "Taxable amount"), Money("gst", "GST"), Money("total", "Return value")],
            (info, q, ct) => Table(info, q, ReturnsByProduct(q), ct));

        Add("returns.customer", ReportAreas.Returns, "Returns by customer", "Approved and completed returns per customer.",
            [F.Dates, F.Customer], ReportDefaultRanges.Month, "total", true, Bar("customerName", "total"),
            [Text("customerName", "Customer"), .. ReturnMoney()],
            (info, q, ct) => Table(info, q, ReturnsByCustomer(q), ct));

        Add("returns.reasons", ReportAreas.Returns, "Return reasons", "Approved and completed returns per reason.",
            [F.Dates, F.Customer], ReportDefaultRanges.Month, "returns", true, Pie("reasonCode", "returns"),
            [Status("reasonCode", "Reason"), .. ReturnMoney()],
            (info, q, ct) => Table(info, q, ReturnsByReason(q), ct));

        Add("returns.refunds", ReportAreas.Returns, "Refunds", "Refunds paid out in the period.",
            [F.Dates, F.Customer], ReportDefaultRanges.Month, "refundDate", true, null,
            [Text("refundNumber", "Refund"), Date("refundDate", "Date"), Text("returnNumber", "Return"), Text("customerName", "Customer"),
             Text("methodName", "Method"), Text("referenceNumber", "Reference"), Money("amount", "Amount")],
            (info, q, ct) => Table(info, q, Refunds(q), ct));

        Add("returns.credits", ReportAreas.Returns, "Customer credit issued", "Credit issued to customers against returns in the period.",
            [F.Dates, F.Customer], ReportDefaultRanges.Month, "createdAt", true, null,
            [Stamp("createdAt", "Issued"), Text("customerName", "Customer"), Text("returnNumber", "Return"), Money("amount", "Amount"),
             Money("balanceAfter", "Balance after", total: false), Text("remarks", "Remarks")],
            (info, q, ct) => Table(info, q, CreditsIssued(q), ct));

        Add("returns.replacements", ReportAreas.Returns, "Replacements", "Replacement orders created in the period with quantities and value.",
            [F.Dates, F.Customer], ReportDefaultRanges.Month, "createdAt", true, null,
            [Stamp("createdAt", "Created"), Text("returnNumber", "Return"), Text("orderNumber", "Replacement order"),
             Text("customerName", "Customer"), Status("orderStatus", "Order status"), Qty("quantity", "Quantity"),
             Money("replacementValue", "Replacement value"), Money("appliedReturnAmount", "Return value applied"),
             Money("priceDifference", "Price difference")],
            (info, q, ct) => Table(info, q, Replacements(q), ct));

        Add("returns.credit_notes", ReportAreas.Returns, "Credit notes", "GST credit notes generated in the period.",
            [F.Dates, F.Customer], ReportDefaultRanges.Month, "creditNoteDate", true, null,
            [Text("creditNoteNumber", "Credit note"), Date("creditNoteDate", "Date"), Text("invoiceNumber", "Invoice"),
             Text("returnNumber", "Return"), Text("customerName", "Customer"), Status("gstTreatment", "GST treatment"),
             Money("taxable", "Taxable amount"), Money("gst", "GST"), Money("total", "Total")],
            (info, q, ct) => Table(info, q, CreditNotes(q), ct));
    }

    private IQueryable<ReturnStatusRow> ReturnsByStatus(ReportQuery q) =>
        ShopReturns(q).GroupBy(x => x.Status).Select(g => new ReturnStatusRow
        {
            Status = g.Key,
            Returns = g.Count(),
            Taxable = g.Sum(x => x.TaxableAmount),
            Gst = g.Sum(x => x.TaxAmount),
            Total = g.Sum(x => x.TotalAmount),
            Resolved = g.Sum(x => x.ResolvedAmount),
        });

    private IQueryable<ReturnGroupRow> ReturnsByProduct(ReportQuery q)
    {
        var items =
            from item in db.SalesReturnItems.IgnoreQueryFilters()
            where item.TenantId == q.TenantId && item.ShopId == q.ShopId
            join r in AcceptedReturns(q) on item.SalesReturnId equals r.SalesReturnId
            select item;
        if (q.ProductId is Guid productId) items = items.Where(x => x.ProductId == productId);
        if (q.ProductSkuId is Guid skuId) items = items.Where(x => x.ProductSkuId == skuId);
        return items.GroupBy(x => x.ProductSkuId).Select(g => new ReturnGroupRow
        {
            ProductSkuId = g.Key,
            SkuCode = g.Max(x => x.SkuCodeSnapshot),
            ProductName = g.Max(x => x.ProductNameSnapshot),
            UnitName = g.Max(x => x.UnitNameSnapshot),
            Returns = g.Select(x => x.SalesReturnId).Distinct().Count(),
            Quantity = g.Sum(x => x.Quantity),
            Taxable = g.Sum(x => x.TaxableAmount),
            Gst = g.Sum(x => x.TaxAmount),
            Total = g.Sum(x => x.TotalAmount),
        });
    }

    private IQueryable<ReturnGroupRow> ReturnsByCustomer(ReportQuery q)
    {
        var accepted = AcceptedReturns(q);
        return accepted.GroupBy(x => x.CustomerId).Select(g => new ReturnGroupRow
        {
            CustomerId = g.Key,
            CustomerName = db.Customers.IgnoreQueryFilters().Where(cn => cn.CustomerId == g.Key).Select(cn => cn.CustomerName).FirstOrDefault(),
            Returns = g.Count(),
            Quantity = db.SalesReturnItems.IgnoreQueryFilters()
                .Where(i => i.TenantId == q.TenantId && i.ShopId == q.ShopId
                    && accepted.Any(r => r.SalesReturnId == i.SalesReturnId && r.CustomerId == g.Key))
                .Sum(i => (decimal?)i.Quantity) ?? 0,
            Taxable = g.Sum(x => x.TaxableAmount),
            Gst = g.Sum(x => x.TaxAmount),
            Total = g.Sum(x => x.TotalAmount),
            Resolved = g.Sum(x => x.ResolvedAmount),
        });
    }

    private IQueryable<ReturnGroupRow> ReturnsByReason(ReportQuery q)
    {
        var accepted = AcceptedReturns(q);
        return accepted.GroupBy(x => x.ReasonCode).Select(g => new ReturnGroupRow
        {
            ReasonCode = g.Key,
            Returns = g.Count(),
            Quantity = db.SalesReturnItems.IgnoreQueryFilters()
                .Where(i => i.TenantId == q.TenantId && i.ShopId == q.ShopId
                    && accepted.Any(r => r.SalesReturnId == i.SalesReturnId && r.ReasonCode == g.Key))
                .Sum(i => (decimal?)i.Quantity) ?? 0,
            Taxable = g.Sum(x => x.TaxableAmount),
            Gst = g.Sum(x => x.TaxAmount),
            Total = g.Sum(x => x.TotalAmount),
            Resolved = g.Sum(x => x.ResolvedAmount),
        });
    }

    private IQueryable<RefundRow> Refunds(ReportQuery q)
    {
        var refunds = db.RefundTransactions.IgnoreQueryFilters().Where(x => x.TenantId == q.TenantId && x.ShopId == q.ShopId);
        if (q.From is DateOnly from) refunds = refunds.Where(x => x.RefundDate >= from);
        if (q.To is DateOnly to) refunds = refunds.Where(x => x.RefundDate <= to);
        if (q.CustomerId is Guid customerId) refunds = refunds.Where(x => x.CustomerId == customerId);
        return refunds.Select(x => new RefundRow
        {
            RefundNumber = x.RefundNumber,
            RefundDate = x.RefundDate,
            ReturnNumber = db.SalesReturns.IgnoreQueryFilters().Where(r => r.SalesReturnId == x.SalesReturnId).Select(r => r.ReturnNumber).FirstOrDefault(),
            CustomerName = db.Customers.IgnoreQueryFilters().Where(cn => cn.CustomerId == x.CustomerId).Select(cn => cn.CustomerName).FirstOrDefault(),
            MethodName = x.MethodNameSnapshot,
            ReferenceNumber = x.ReferenceNumber,
            Amount = x.Amount,
        });
    }

    private IQueryable<CreditIssuedRow> CreditsIssued(ReportQuery q)
    {
        var credits = db.CustomerCreditTransactions.IgnoreQueryFilters()
            .Where(x => x.TenantId == q.TenantId && x.ShopId == q.ShopId && x.TransactionType == CustomerCreditTransactionTypes.Issued);
        if (q.FromUtc is DateTimeOffset from) credits = credits.Where(x => x.CreatedAt >= from);
        if (q.ToUtc is DateTimeOffset to) credits = credits.Where(x => x.CreatedAt < to);
        if (q.CustomerId is Guid customerId) credits = credits.Where(x => x.CustomerId == customerId);
        return credits.Select(x => new CreditIssuedRow
        {
            CreatedAt = x.CreatedAt,
            CustomerName = db.Customers.IgnoreQueryFilters().Where(cn => cn.CustomerId == x.CustomerId).Select(cn => cn.CustomerName).FirstOrDefault(),
            ReturnNumber = db.SalesReturns.IgnoreQueryFilters().Where(r => r.SalesReturnId == x.SalesReturnId).Select(r => r.ReturnNumber).FirstOrDefault(),
            Amount = x.Amount,
            BalanceAfter = x.BalanceAfter,
            Remarks = x.Remarks,
        });
    }

    private IQueryable<ReplacementRow> Replacements(ReportQuery q)
    {
        var replacements =
            from replacement in db.ReplacementOrders.IgnoreQueryFilters()
            where replacement.TenantId == q.TenantId && replacement.ShopId == q.ShopId
            join order in db.Orders.IgnoreQueryFilters() on replacement.OrderId equals order.OrderId
            select new { replacement, order };
        if (q.FromUtc is DateTimeOffset from) replacements = replacements.Where(x => x.replacement.CreatedAt >= from);
        if (q.ToUtc is DateTimeOffset to) replacements = replacements.Where(x => x.replacement.CreatedAt < to);
        if (q.CustomerId is Guid customerId) replacements = replacements.Where(x => x.order.CustomerId == customerId);
        return replacements.Select(x => new ReplacementRow
        {
            CreatedAt = x.replacement.CreatedAt,
            ReturnNumber = db.SalesReturns.IgnoreQueryFilters().Where(r => r.SalesReturnId == x.replacement.SalesReturnId).Select(r => r.ReturnNumber).FirstOrDefault(),
            OrderNumber = x.replacement.OrderNumberSnapshot,
            CustomerName = db.Customers.IgnoreQueryFilters().Where(cn => cn.CustomerId == x.order.CustomerId).Select(cn => cn.CustomerName).FirstOrDefault(),
            OrderStatus = x.order.Status,
            Quantity = db.OrderItems.IgnoreQueryFilters().Where(i => i.OrderId == x.order.OrderId).Sum(i => (decimal?)i.Quantity) ?? 0,
            ReplacementValue = x.replacement.ReplacementValue,
            AppliedReturnAmount = x.replacement.AppliedReturnAmount,
            PriceDifference = x.replacement.PriceDifference,
        });
    }

    private IQueryable<CreditNoteRow> CreditNotes(ReportQuery q)
    {
        var notes = db.CreditNotes.IgnoreQueryFilters().Where(x => x.TenantId == q.TenantId && x.ShopId == q.ShopId);
        if (q.From is DateOnly from) notes = notes.Where(x => x.CreditNoteDate >= from);
        if (q.To is DateOnly to) notes = notes.Where(x => x.CreditNoteDate <= to);
        if (q.CustomerId is Guid customerId) notes = notes.Where(x => x.CustomerId == customerId);
        return notes.Select(x => new CreditNoteRow
        {
            CreditNoteId = x.CreditNoteId,
            CreditNoteNumber = x.CreditNoteNumber,
            CreditNoteDate = x.CreditNoteDate,
            InvoiceNumber = x.InvoiceNumberSnapshot,
            ReturnNumber = x.ReturnNumberSnapshot,
            CustomerName = db.Customers.IgnoreQueryFilters().Where(cn => cn.CustomerId == x.CustomerId).Select(cn => cn.CustomerName).FirstOrDefault(),
            GstTreatment = x.GstTreatment,
            Taxable = x.TaxableAmount,
            Gst = x.TaxAmount,
            Total = x.TotalAmount,
        });
    }
}
