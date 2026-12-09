using Microsoft.EntityFrameworkCore;
using Vyapar.Application.Reports;
using Vyapar.Domain.Entities.Billing;
using Vyapar.Domain.Entities.Inventory;
using Vyapar.Domain.Entities.Orders;
using Vyapar.Domain.Entities.Returns;

namespace Vyapar.Infrastructure.Reporting;

/// <summary>
/// Dashboard figures. Each section is computed only when the caller may see it. Definitions:
/// <list type="bullet">
/// <item>Sales: issued invoices dated in the range (grand total incl. GST); net sales subtract credit notes in the range.
/// Today's and this month's sales ignore the selected range.</item>
/// <item>Orders: orders created in the range, per status; pending bulk quantity and pending fulfillments are current.</item>
/// <item>Invoices: invoices dated in the range per payment status (overdue = unpaid or partly paid past due);
/// outstanding and overdue amounts are current, across all open invoices.</item>
/// <item>Payments: recorded payments dated in the range; customer credit is shown apart, not as money received.</item>
/// <item>Customers: linked to the shop; new = linked in the range; active = invoiced in the range.</item>
/// </list>
/// </summary>
public sealed partial class ReportEngine
{
    public async Task<DashboardData> GetDashboardAsync(DashboardQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var ct = cancellationToken;
        var s = query.Sections;
        var q = new ReportQuery
        {
            TenantId = query.TenantId,
            ShopId = query.ShopId,
            Today = query.Today,
            From = query.From,
            To = query.To,
            FromUtc = query.FromUtc,
            ToUtc = query.ToUtc,
        };
        var unbounded = q with { From = null, To = null, FromUtc = null, ToUtc = null };

        DashboardSales? sales = null;
        IReadOnlyList<DashboardPoint> trend = [];
        IReadOnlyList<DashboardPoint> topProducts = [];
        var trendGrouping = query.To.DayNumber - query.From.DayNumber > 62 ? "month" : "day";
        if (s.HasFlag(DashboardSections.Sales))
        {
            var totals = await IssuedInvoices(q).GroupBy(_ => 1).Select(g => new
            {
                Total = g.Sum(x => x.GrandTotal),
                Count = g.Count(),
                Gross = g.Sum(x => x.Subtotal),
                Discount = g.Sum(x => x.DiscountAmount),
                Taxable = g.Sum(x => x.TaxableAmount),
                Gst = g.Sum(x => x.TaxAmount),
                Adjustments = g.Sum(x => x.AdjustmentAmount),
            }).FirstOrDefaultAsync(ct);
            var returnsAmount = await db.CreditNotes.IgnoreQueryFilters()
                .Where(x => x.TenantId == q.TenantId && x.ShopId == q.ShopId && x.CreditNoteDate >= query.From && x.CreditNoteDate <= query.To)
                .SumAsync(x => (decimal?)x.TotalAmount, ct) ?? 0;
            var todaySales = await IssuedInvoices(q with { From = query.Today, To = query.Today }).SumAsync(x => (decimal?)x.GrandTotal, ct) ?? 0;
            var monthStart = new DateOnly(query.Today.Year, query.Today.Month, 1);
            var monthSales = await IssuedInvoices(q with { From = monthStart, To = query.Today }).SumAsync(x => (decimal?)x.GrandTotal, ct) ?? 0;
            var total = totals?.Total ?? 0;
            sales = new DashboardSales(total, totals?.Count ?? 0, totals?.Gross ?? 0, totals?.Discount ?? 0, totals?.Taxable ?? 0,
                totals?.Gst ?? 0, totals?.Adjustments ?? 0, returnsAmount, total - returnsAmount, todaySales, monthSales);

            var sold = await SalesByPeriodAsync(q with { GroupBy = trendGrouping }, ct);
            trend = FillTrend(sold.Select(x => (x.PeriodStart, x.Total, x.Invoices)), query.From, query.To, trendGrouping);
            topProducts = (await SalesByProduct(q).OrderByDescending(x => x.Total).ThenBy(x => x.ProductName).Take(5).ToListAsync(ct))
                .Select(x => new DashboardPoint(x.ProductId?.ToString() ?? string.Empty, x.ProductName ?? string.Empty, x.Total, (int)Math.Round(x.Quantity)))
                .ToList();
        }

        DashboardOrders? orders = null;
        IReadOnlyList<DashboardPoint> ordersByStatus = [];
        IReadOnlyList<DashboardRecentOrder> recentOrders = [];
        if (s.HasFlag(DashboardSections.Orders))
        {
            var byStatus = await OrdersByStatus(q).ToListAsync(ct);
            int Count(string status) => byStatus.FirstOrDefault(x => x.Status == status)?.Orders ?? 0;
            var pendingBulk = await BulkPending(unbounded).SumAsync(x => (decimal?)x.Pending, ct) ?? 0;
            var pendingFulfillments = await (
                from f in db.OrderFulfillments.IgnoreQueryFilters()
                where f.TenantId == q.TenantId && f.ShopId == q.ShopId && OpenFulfillmentStatuses.Contains(f.Status)
                join o in db.Orders.IgnoreQueryFilters() on f.OrderId equals o.OrderId
                where o.Status != OrderStatusCodes.Cancelled && o.Status != OrderStatusCodes.Completed
                select f).CountAsync(ct);
            orders = new DashboardOrders(
                byStatus.Where(x => x.Status != OrderStatusCodes.Draft).Sum(x => x.Orders),
                Count(OrderStatusCodes.Draft), Count(OrderStatusCodes.PendingConfirmation), Count(OrderStatusCodes.Confirmed),
                Count(OrderStatusCodes.Processing), Count(OrderStatusCodes.ReadyForCollection), Count(OrderStatusCodes.Completed),
                Count(OrderStatusCodes.Cancelled),
                byStatus.Where(x => x.Status != OrderStatusCodes.Draft && x.Status != OrderStatusCodes.Cancelled).Sum(x => x.OrderValue),
                byStatus.Where(x => x.Status != OrderStatusCodes.Draft).Sum(x => x.BulkOrders),
                pendingBulk, pendingFulfillments);
            ordersByStatus = byStatus.Select(x => new DashboardPoint(x.Status, x.Status, x.OrderValue, x.Orders)).ToList();
            recentOrders = await ShopOrders(unbounded).Where(x => x.Status != OrderStatusCodes.Draft)
                .OrderByDescending(x => x.CreatedAt).Take(5)
                .Select(x => new DashboardRecentOrder(x.OrderId, x.OrderNumber, db.Customers.IgnoreQueryFilters().Where(cn => cn.CustomerId == x.CustomerId).Select(cn => cn.CustomerName).FirstOrDefault() ?? string.Empty,
                    x.Status, x.IsBulkOrder, x.GrandTotal, x.CreatedAt))
                .ToListAsync(ct);
        }

        DashboardInvoices? invoices = null;
        if (s.HasFlag(DashboardSections.Invoices))
        {
            var today = query.Today;
            var inRange = await ShopInvoices(q).Where(x => x.InvoiceDate >= query.From && x.InvoiceDate <= query.To)
                .GroupBy(x => new
                {
                    x.Status,
                    Effective = (x.PaymentStatus == InvoicePaymentStatuses.Unpaid || x.PaymentStatus == InvoicePaymentStatuses.PartiallyPaid) && x.DueDate < today
                        ? InvoicePaymentStatuses.Overdue
                        : x.PaymentStatus,
                })
                .Select(g => new { g.Key.Status, g.Key.Effective, Count = g.Count() })
                .ToListAsync(ct);
            int Issued(string status) => inRange.Where(x => x.Status == InvoiceStatuses.Issued && x.Effective == status).Sum(x => x.Count);
            var open = await IssuedInvoices(unbounded).Where(x => x.OutstandingAmount > 0).GroupBy(_ => 1).Select(g => new
            {
                Count = g.Count(),
                Outstanding = g.Sum(x => x.OutstandingAmount),
                Overdue = g.Where(x => x.DueDate < today).Sum(x => x.OutstandingAmount),
            }).FirstOrDefaultAsync(ct);
            invoices = new DashboardInvoices(
                inRange.Where(x => x.Status == InvoiceStatuses.Issued).Sum(x => x.Count),
                Issued(InvoicePaymentStatuses.Paid), Issued(InvoicePaymentStatuses.PartiallyPaid), Issued(InvoicePaymentStatuses.Unpaid),
                Issued(InvoicePaymentStatuses.Overdue), inRange.Where(x => x.Status == InvoiceStatuses.Cancelled).Sum(x => x.Count),
                open?.Outstanding ?? 0, open?.Overdue ?? 0, open?.Count ?? 0);
        }

        DashboardPayments? payments = null;
        IReadOnlyList<DashboardRecentPayment> recentPayments = [];
        if (s.HasFlag(DashboardSections.Payments))
        {
            var byMethod = await PaymentsByMethod(q).ToListAsync(ct);
            var money = byMethod.Where(x => x.MethodCode != PaymentMethodCodes.CustomerCredit).ToList();
            payments = new DashboardPayments(
                money.Sum(x => x.Amount), money.Sum(x => x.Payments),
                byMethod.Where(x => x.MethodCode == PaymentMethodCodes.CustomerCredit).Sum(x => x.Amount),
                byMethod.OrderByDescending(x => x.Amount).Select(x => new DashboardPoint(x.MethodCode, x.MethodName, x.Amount, x.Payments)).ToList());
            recentPayments = await RecordedPayments(unbounded)
                .OrderByDescending(x => x.PaymentDate).ThenByDescending(x => x.RecordedAt).Take(5)
                .Select(x => new DashboardRecentPayment(x.PaymentId, x.PaymentNumber, db.Customers.IgnoreQueryFilters().Where(cn => cn.CustomerId == x.CustomerId).Select(cn => cn.CustomerName).FirstOrDefault() ?? string.Empty,
                    x.MethodNameSnapshot, x.Amount, x.PaymentDate))
                .ToListAsync(ct);
        }

        DashboardCustomers? customers = null;
        if (s.HasFlag(DashboardSections.Customers))
        {
            var mappings = db.CustomerShopMappings.IgnoreQueryFilters().Where(x => x.TenantId == q.TenantId && x.ShopId == q.ShopId);
            customers = new DashboardCustomers(
                await mappings.CountAsync(ct),
                await mappings.CountAsync(x => x.CreatedAt >= query.FromUtc && x.CreatedAt < query.ToUtc, ct),
                await IssuedInvoices(q).Select(x => x.CustomerId).Distinct().CountAsync(ct));
        }

        DashboardReturns? returns = null;
        if (s.HasFlag(DashboardSections.Returns))
        {
            var accepted = await AcceptedReturns(q).GroupBy(_ => 1)
                .Select(g => new { Count = g.Count(), Value = g.Sum(x => x.TotalAmount) }).FirstOrDefaultAsync(ct);
            var pending = await ShopReturns(unbounded).CountAsync(x => x.Status == SalesReturnStatuses.PendingApproval, ct);
            var refunded = await db.RefundTransactions.IgnoreQueryFilters()
                .Where(x => x.TenantId == q.TenantId && x.ShopId == q.ShopId && x.RefundDate >= query.From && x.RefundDate <= query.To)
                .SumAsync(x => (decimal?)x.Amount, ct) ?? 0;
            var credit = await db.CustomerCreditTransactions.IgnoreQueryFilters()
                .Where(x => x.TenantId == q.TenantId && x.ShopId == q.ShopId && x.TransactionType == CustomerCreditTransactionTypes.Issued
                    && x.CreatedAt >= query.FromUtc && x.CreatedAt < query.ToUtc)
                .SumAsync(x => (decimal?)x.Amount, ct) ?? 0;
            var notes = await db.CreditNotes.IgnoreQueryFilters()
                .CountAsync(x => x.TenantId == q.TenantId && x.ShopId == q.ShopId && x.CreditNoteDate >= query.From && x.CreditNoteDate <= query.To, ct);
            returns = new DashboardReturns(accepted?.Count ?? 0, accepted?.Value ?? 0, pending, refunded, credit, notes);
        }

        DashboardInventory? inventory = null;
        if (s.HasFlag(DashboardSections.Inventory) && query.InventoryEnabled)
        {
            var stock = db.InventoryStock.IgnoreQueryFilters().Where(x => x.TenantId == q.TenantId && x.ShopId == q.ShopId);
            var totals = await stock.GroupBy(_ => 1).Select(g => new
            {
                Stocked = g.Where(x => x.OnHandQuantity != 0).Select(x => x.ProductSkuId).Distinct().Count(),
                Available = g.Sum(x => x.OnHandQuantity - x.ReservedQuantity),
                Damaged = g.Sum(x => x.DamagedQuantity),
                Defective = g.Sum(x => x.DefectiveQuantity),
            }).FirstOrDefaultAsync(ct);
            var lowCount = await Stock(unbounded, "low").CountAsync(ct);
            var low = await Stock(unbounded, "low").OrderBy(x => x.Available - (x.Minimum ?? 0)).ThenBy(x => x.SkuCode).Take(5)
                .Select(x => new DashboardLowStock(x.ProductSkuId, x.SkuCode, x.ProductName, x.WarehouseName, x.Available, x.Minimum ?? 0))
                .ToListAsync(ct);
            inventory = new DashboardInventory(lowCount, totals?.Stocked ?? 0, totals?.Available ?? 0, totals?.Damaged ?? 0, totals?.Defective ?? 0, low);
        }

        DashboardApprovals? approvals = null;
        if (s.HasFlag(DashboardSections.Approvals))
        {
            approvals = new DashboardApprovals(
                s.HasFlag(DashboardSections.Orders)
                    ? await ShopOrders(unbounded).CountAsync(x => x.Status == OrderStatusCodes.PendingConfirmation, ct) : 0,
                s.HasFlag(DashboardSections.Returns)
                    ? await ShopReturns(unbounded).CountAsync(x => x.Status == SalesReturnStatuses.PendingApproval, ct) : 0,
                s.HasFlag(DashboardSections.Inventory) && query.InventoryEnabled
                    ? await db.InventoryAdjustments.IgnoreQueryFilters()
                        .CountAsync(x => x.TenantId == q.TenantId && x.ShopId == q.ShopId && x.Status == InventoryAdjustmentStatuses.PendingApproval, ct)
                    : 0,
                s.HasFlag(DashboardSections.Orders)
                    ? await db.BulkOrderAmendments.IgnoreQueryFilters()
                        .CountAsync(x => x.TenantId == q.TenantId && x.ShopId == q.ShopId && x.Status == BulkOrderAmendmentStatuses.Requested, ct)
                    : 0);
        }

        return new DashboardData(query.From, query.To, sales, orders, invoices, payments, customers, returns, inventory, approvals,
            trend, trendGrouping, ordersByStatus, topProducts, recentOrders, recentPayments, DateTimeOffset.UtcNow);
    }

    /// <summary>
    /// One point per day (or month) of the range, zero where nothing was sold, so the trend line shows quiet days
    /// instead of joining sales days directly. A very long range (the "all" preset) starts at the first sale.
    /// </summary>
    internal static List<DashboardPoint> FillTrend(IEnumerable<(DateOnly PeriodStart, decimal Total, int Invoices)> points, DateOnly from, DateOnly to, string grouping)
    {
        var known = points.ToDictionary(x => x.PeriodStart);
        var monthly = grouping == "month";
        DateOnly Start(DateOnly d) => monthly ? new DateOnly(d.Year, d.Month, 1) : d;
        DateOnly Next(DateOnly d) => monthly ? d.AddMonths(1) : d.AddDays(1);
        var first = Start(from);
        var last = Start(to);
        var span = monthly ? (last.Year - first.Year) * 12 + last.Month - first.Month : last.DayNumber - first.DayNumber;
        if (span > 36 && monthly)
        {
            first = known.Count == 0 ? last : known.Keys.Min();
        }

        var result = new List<DashboardPoint>();
        for (var day = first; day <= last; day = Next(day))
        {
            known.TryGetValue(day, out var point);
            result.Add(new DashboardPoint(day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                PeriodLabel(day, grouping), point.Total, point.Invoices));
        }

        return result;
    }
}
