using Microsoft.EntityFrameworkCore;
using Vyapar.Application.Reports;
using Vyapar.Domain.Entities.Billing;
using Vyapar.Domain.Entities.Orders;

namespace Vyapar.Infrastructure.Reporting;

/// <summary>
/// Orders are commitments, not sales: order values are what was ordered, and the invoiced column shows how much of
/// each order has become an issued invoice. Bulk pending quantity is ordered minus fulfilled (cancelled fulfillments
/// excluded) on open bulk orders whose remainder has not been closed — the same rule as the bulk-order screen.
/// </summary>
public sealed partial class ReportEngine
{
    private static readonly string[] OpenOrderStatuses =
        [OrderStatusCodes.Confirmed, OrderStatusCodes.Processing, OrderStatusCodes.ReadyForCollection];

    private static readonly string[] OpenFulfillmentStatuses =
        [OrderFulfillmentStatuses.Pending, OrderFulfillmentStatuses.Scheduled, OrderFulfillmentStatuses.InProgress];

    public sealed class OrderStatusRow
    {
        public string Status { get; init; } = string.Empty;
        public int Orders { get; init; }
        public int BulkOrders { get; init; }
        public decimal OrderValue { get; init; }
    }

    public sealed class OrderListRow
    {
        public Guid OrderId { get; init; }
        public string OrderNumber { get; init; } = string.Empty;
        public DateTimeOffset CreatedAt { get; init; }
        public Guid CustomerId { get; init; }
        public string? CustomerName { get; init; }
        public string OrderType { get; init; } = string.Empty;
        public string FulfillmentType { get; init; } = string.Empty;
        public string Status { get; init; } = string.Empty;
        public int Lines { get; init; }
        public decimal Quantity { get; init; }
        public decimal OrderValue { get; init; }
        public decimal Invoiced { get; init; }
    }

    public sealed class BulkPendingRow
    {
        public Guid OrderId { get; init; }
        public string OrderNumber { get; init; } = string.Empty;
        public string? CustomerName { get; init; }
        public string Status { get; init; } = string.Empty;
        public string SkuCode { get; init; } = string.Empty;
        public string ProductName { get; init; } = string.Empty;
        public string UnitName { get; init; } = string.Empty;
        public decimal Ordered { get; init; }
        public decimal Fulfilled { get; init; }
        public decimal Pending { get; init; }
    }

    public sealed class FulfillmentRow
    {
        public Guid OrderId { get; init; }
        public string OrderNumber { get; init; } = string.Empty;
        public string? CustomerName { get; init; }
        public int FulfillmentNumber { get; init; }
        public DateOnly? ScheduledDate { get; init; }
        public DateOnly? FulfilledDate { get; init; }
        public string Status { get; init; } = string.Empty;
        public decimal Planned { get; init; }
        public decimal Fulfilled { get; init; }
        public decimal Shortfall { get; init; }
    }

    public sealed class CustomerOrdersRow
    {
        public Guid CustomerId { get; init; }
        public string? CustomerName { get; init; }
        public int Orders { get; init; }
        public int Open { get; init; }
        public int Completed { get; init; }
        public int Cancelled { get; init; }
        public decimal OrderValue { get; init; }
        public DateTimeOffset LastOrderAt { get; init; }
    }

    private void RegisterOrders()
    {
        Add("orders.status", ReportAreas.Orders, "Orders by status", "Orders created in the period, counted per status.",
            [F.Dates, F.Customer, F.Bulk], ReportDefaultRanges.Month, "orders", true, Pie("status", "orders"),
            [Status("status", "Status"), Count("orders", "Orders"), Count("bulkOrders", "Bulk orders"), Money("orderValue", "Order value")],
            (info, q, ct) => Table(info, q, OrdersByStatus(q), ct),
            "Order value is what was ordered, not sales. Sales are issued invoices.");

        Add("orders.list", ReportAreas.Orders, "Order register",
            "Orders created in the period with status, value and how much has been invoiced. Filter by status, customer or bulk orders.",
            [F.Dates, F.Customer, F.Status, F.Bulk], ReportDefaultRanges.Month, "createdAt", true, null,
            [Text("orderNumber", "Order"), Stamp("createdAt", "Created"), Text("customerName", "Customer"), Text("orderType", "Type"),
             Text("fulfillmentType", "Fulfilment"), Status("status", "Status"), Count("lines", "Lines", total: false),
             Qty("quantity", "Quantity"), Money("orderValue", "Order value"), Money("invoiced", "Invoiced")],
            (info, q, ct) => Table(info, q, OrderList(q), ct));

        Add("orders.bulk_pending", ReportAreas.Orders, "Pending bulk quantities",
            "Quantities still to be fulfilled on open bulk orders, per line.",
            [F.Customer, F.Product, F.Sku], ReportDefaultRanges.None, "pending", true, Bar("skuCode", "pending"),
            [Text("orderNumber", "Order"), Text("customerName", "Customer"), Status("status", "Status"), Text("skuCode", "SKU"),
             Text("productName", "Product"), Text("unitName", "Unit"), Qty("ordered", "Ordered"), Qty("fulfilled", "Fulfilled"),
             Qty("pending", "Pending")],
            (info, q, ct) => Table(info, q, BulkPending(q), ct));

        Add("orders.fulfillments", ReportAreas.Orders, "Fulfillment history",
            "Fulfillments scheduled or recorded in the period with planned and fulfilled quantities; a shortfall marks a partial fulfillment.",
            [F.Dates, F.Customer, F.Status], ReportDefaultRanges.Month, "fulfilledDate", true, null,
            [Text("orderNumber", "Order"), Text("customerName", "Customer"), Count("fulfillmentNumber", "No.", total: false),
             Date("scheduledDate", "Scheduled"), Date("fulfilledDate", "Fulfilled"), Status("status", "Status"),
             Qty("planned", "Planned"), Qty("fulfilled", "Fulfilled qty"), Qty("shortfall", "Shortfall")],
            (info, q, ct) => Table(info, q, Fulfillments(q), ct));

        Add("orders.customers", ReportAreas.Orders, "Orders by customer", "Order counts and order value per customer.",
            [F.Dates, F.Customer, F.Bulk], ReportDefaultRanges.Month, "orders", true, Bar("customerName", "orders"),
            [Text("customerName", "Customer"), Count("orders", "Orders"), Count("open", "Open"), Count("completed", "Completed"),
             Count("cancelled", "Cancelled"), Money("orderValue", "Order value"), Stamp("lastOrderAt", "Last order")],
            (info, q, ct) => Table(info, q, OrdersByCustomer(q), ct),
            "Order value excludes cancelled orders.");
    }

    private IQueryable<OrderStatusRow> OrdersByStatus(ReportQuery q) =>
        ShopOrders(q).GroupBy(x => x.Status).Select(g => new OrderStatusRow
        {
            Status = g.Key,
            Orders = g.Count(),
            BulkOrders = g.Count(x => x.IsBulkOrder),
            OrderValue = g.Sum(x => x.GrandTotal),
        });

    private IQueryable<OrderListRow> OrderList(ReportQuery q)
    {
        var orders = ShopOrders(q);
        if (!string.IsNullOrWhiteSpace(q.Status)) orders = orders.Where(x => x.Status == q.Status);
        return orders.Select(x => new OrderListRow
        {
            OrderId = x.OrderId,
            OrderNumber = x.OrderNumber,
            CreatedAt = x.CreatedAt,
            CustomerId = x.CustomerId,
            CustomerName = db.Customers.IgnoreQueryFilters().Where(cn => cn.CustomerId == x.CustomerId).Select(cn => cn.CustomerName).FirstOrDefault(),
            OrderType = x.IsBulkOrder ? "bulk" : "normal",
            FulfillmentType = x.FulfillmentType,
            Status = x.Status,
            Lines = db.OrderItems.IgnoreQueryFilters().Count(i => i.OrderId == x.OrderId),
            Quantity = db.OrderItems.IgnoreQueryFilters().Where(i => i.OrderId == x.OrderId).Sum(i => (decimal?)i.Quantity) ?? 0,
            OrderValue = x.GrandTotal,
            Invoiced = db.Invoices.IgnoreQueryFilters()
                .Where(i => i.OrderId == x.OrderId && i.Status == InvoiceStatuses.Issued).Sum(i => (decimal?)i.GrandTotal) ?? 0,
        });
    }

    private IQueryable<BulkPendingRow> BulkPending(ReportQuery q)
    {
        var lines =
            from order in ShopOrders(q, applyDates: false)
            where order.IsBulkOrder && OpenOrderStatuses.Contains(order.Status) && order.RemainingClosedAt == null
            join item in db.OrderItems.IgnoreQueryFilters() on order.OrderId equals item.OrderId
            select new { order, item };
        if (q.ProductId is Guid productId) lines = lines.Where(x => x.item.ProductId == productId);
        if (q.ProductSkuId is Guid skuId) lines = lines.Where(x => x.item.ProductSkuId == skuId);
        return lines.Select(x => new
            {
                x.order,
                x.item,
                Fulfilled = db.OrderFulfillmentItems.IgnoreQueryFilters()
                    .Where(f => f.OrderItemId == x.item.OrderItemId && f.Fulfillment.Status != OrderFulfillmentStatuses.Cancelled)
                    .Sum(f => (decimal?)f.FulfilledQuantity) ?? 0,
            })
            .Where(x => x.item.Quantity - x.Fulfilled > 0)
            .Select(x => new BulkPendingRow
            {
                OrderId = x.order.OrderId,
                OrderNumber = x.order.OrderNumber,
                CustomerName = db.Customers.IgnoreQueryFilters().Where(cn => cn.CustomerId == x.order.CustomerId).Select(cn => cn.CustomerName).FirstOrDefault(),
                Status = x.order.Status,
                SkuCode = x.item.SkuCodeSnapshot,
                ProductName = x.item.ProductNameSnapshot,
                UnitName = x.item.UnitNameSnapshot,
                Ordered = x.item.Quantity,
                Fulfilled = x.Fulfilled,
                Pending = x.item.Quantity - x.Fulfilled,
            });
    }

    private IQueryable<FulfillmentRow> Fulfillments(ReportQuery q)
    {
        var fulfillments =
            from fulfillment in db.OrderFulfillments.IgnoreQueryFilters()
            where fulfillment.TenantId == q.TenantId && fulfillment.ShopId == q.ShopId
            join order in ShopOrders(q, applyDates: false) on fulfillment.OrderId equals order.OrderId
            select new { fulfillment, order, Day = fulfillment.FulfilledDate ?? fulfillment.ScheduledDate };
        if (q.From is DateOnly from) fulfillments = fulfillments.Where(x => x.Day >= from);
        if (q.To is DateOnly to) fulfillments = fulfillments.Where(x => x.Day <= to);
        if (!string.IsNullOrWhiteSpace(q.Status)) fulfillments = fulfillments.Where(x => x.fulfillment.Status == q.Status);
        return fulfillments.Select(x => new FulfillmentRow
        {
            OrderId = x.order.OrderId,
            OrderNumber = x.order.OrderNumber,
            CustomerName = db.Customers.IgnoreQueryFilters().Where(cn => cn.CustomerId == x.order.CustomerId).Select(cn => cn.CustomerName).FirstOrDefault(),
            FulfillmentNumber = x.fulfillment.FulfillmentNumber,
            ScheduledDate = x.fulfillment.ScheduledDate,
            FulfilledDate = x.fulfillment.FulfilledDate,
            Status = x.fulfillment.Status,
            Planned = db.OrderFulfillmentItems.IgnoreQueryFilters()
                .Where(i => i.OrderFulfillmentId == x.fulfillment.OrderFulfillmentId).Sum(i => (decimal?)i.PlannedQuantity) ?? 0,
            Fulfilled = db.OrderFulfillmentItems.IgnoreQueryFilters()
                .Where(i => i.OrderFulfillmentId == x.fulfillment.OrderFulfillmentId).Sum(i => (decimal?)i.FulfilledQuantity) ?? 0,
            Shortfall = x.fulfillment.FulfilledDate == null ? 0 : db.OrderFulfillmentItems.IgnoreQueryFilters()
                .Where(i => i.OrderFulfillmentId == x.fulfillment.OrderFulfillmentId)
                .Sum(i => (decimal?)(i.PlannedQuantity - i.FulfilledQuantity)) ?? 0,
        });
    }

    private IQueryable<CustomerOrdersRow> OrdersByCustomer(ReportQuery q) =>
        ShopOrders(q).Where(x => x.Status != OrderStatusCodes.Draft).GroupBy(x => x.CustomerId).Select(g => new CustomerOrdersRow
        {
            CustomerId = g.Key,
            CustomerName = db.Customers.IgnoreQueryFilters().Where(cn => cn.CustomerId == g.Key).Select(cn => cn.CustomerName).FirstOrDefault(),
            Orders = g.Count(),
            Open = g.Count(x => x.Status != OrderStatusCodes.Completed && x.Status != OrderStatusCodes.Cancelled),
            Completed = g.Count(x => x.Status == OrderStatusCodes.Completed),
            Cancelled = g.Count(x => x.Status == OrderStatusCodes.Cancelled),
            OrderValue = g.Where(x => x.Status != OrderStatusCodes.Cancelled).Sum(x => x.GrandTotal),
            LastOrderAt = g.Max(x => x.CreatedAt),
        });
}
