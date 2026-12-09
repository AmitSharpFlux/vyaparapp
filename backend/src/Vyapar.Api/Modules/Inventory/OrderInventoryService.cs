using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Inventory;
using Vyapar.Domain.Entities.Inventory;
using Vyapar.Domain.Entities.Orders;

namespace Vyapar.Api.Modules.Inventory;

/// <summary>
/// Keeps an order's stock in step with its state. After any order or fulfillment change the order services call
/// <see cref="SyncAsync"/> inside their transaction; it compares what the order should have taken from stock with
/// what its ledger rows say, and posts only the difference:
/// <list type="bullet">
/// <item>Drafts and orders awaiting confirmation hold nothing.</item>
/// <item>Confirmed, processing and ready orders reserve their unfulfilled quantity (when reservation is enabled).</item>
/// <item>A completed normal order has its full quantity deducted; a bulk order has exactly the quantities recorded
/// on its non-cancelled fulfillments deducted (partial fulfillment deducts only what was fulfilled, and cancelling
/// a recorded fulfillment puts its stock back).</item>
/// <item>Cancelled orders, completed orders and closed remainders release whatever is still reserved.</item>
/// </list>
/// Shops without inventory are untouched, so orders work exactly as before.
/// </summary>
public sealed class OrderInventoryService(IInventoryRepository inventory, InventoryContext context, InventoryLedger ledger)
{
    private static readonly string[] ReservingStatuses =
        [OrderStatusCodes.Confirmed, OrderStatusCodes.Processing, OrderStatusCodes.ReadyForCollection];

    public async Task SyncAsync(Order order, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(order);
        var settings = (await context.ShopAsync(ct)).Setting;
        if (settings is null || !settings.InventoryEnabled) return;
        var defaultWarehouse = await context.DefaultWarehouseAsync(settings, ct);

        // Serialises syncs of the same order, so its ledger is read and extended by one transaction at a time.
        await inventory.LockOrderAsync(context.TenantId, context.ShopId, order.OrderId, ct);
        var ledgerRows = await inventory.GetOrderLedgerAsync(order.OrderId, ct);
        var movements = new List<StockMovement>();
        var deductedByLine = new Dictionary<Guid, decimal>();

        // 1. Deductions: target per (line, fulfillment) versus on-hand ledger rows.
        var targets = await DeductionTargetsAsync(order, ct);
        var onHand = ledgerRows.Where(x => x.StockBucket == StockBuckets.OnHand).ToList();
        var deductionKeys = targets.Keys.Union(onHand.Select(x => (x.OrderItemId, x.OrderFulfillmentId))).Distinct();
        foreach (var (itemId, fulfillmentId) in deductionKeys)
        {
            var item = order.Items.SingleOrDefault(x => x.OrderItemId == itemId);
            var rows = onHand.Where(x => x.OrderItemId == itemId && x.OrderFulfillmentId == fulfillmentId).ToList();
            var current = -rows.Sum(x => x.Quantity);
            var target = targets.TryGetValue((itemId, fulfillmentId), out var value) ? value : 0;
            deductedByLine[itemId] = deductedByLine.GetValueOrDefault(itemId) + target;
            if (item is null || target == current) continue;
            if (target > current)
            {
                var warehouse = ReservedWarehouse(ledgerRows, itemId) ?? defaultWarehouse;
                movements.Add(new StockMovement(item.ProductSkuId, warehouse, StockBuckets.OnHand, -(target - current),
                    InventoryTransactionTypes.SalesOut, OrderItemId: itemId, OrderFulfillmentId: fulfillmentId));
            }
            else
            {
                // Put stock back where it was taken from.
                var restore = current - target;
                foreach (var source in rows.GroupBy(x => x.WarehouseId).Select(g => (Warehouse: g.Key, Taken: -g.Sum(x => x.Quantity))).Where(x => x.Taken > 0))
                {
                    var quantity = Math.Min(restore, source.Taken);
                    if (quantity <= 0) break;
                    movements.Add(new StockMovement(item.ProductSkuId, source.Warehouse, StockBuckets.OnHand, quantity,
                        InventoryTransactionTypes.Correction, OrderItemId: itemId, OrderFulfillmentId: fulfillmentId,
                        Remarks: "Fulfillment cancelled; stock restored."));
                    restore -= quantity;
                }
            }
        }

        // 2. Reservations: target per line versus reserved ledger rows.
        var reserving = settings.ReserveStockOnConfirmation && ReservingStatuses.Contains(order.Status) && order.RemainingClosedAt is null;
        var reserved = ledgerRows.Where(x => x.StockBucket == StockBuckets.Reserved).ToList();
        foreach (var item in order.Items)
        {
            var target = reserving ? Math.Max(0, item.Quantity - deductedByLine.GetValueOrDefault(item.OrderItemId)) : 0;
            var lineRows = reserved.Where(x => x.OrderItemId == item.OrderItemId).ToList();
            var current = lineRows.Sum(x => x.Quantity);
            if (target > current)
            {
                movements.Add(new StockMovement(item.ProductSkuId, ReservedWarehouse(ledgerRows, item.OrderItemId) ?? defaultWarehouse,
                    StockBuckets.Reserved, target - current, InventoryTransactionTypes.Reservation, OrderItemId: item.OrderItemId));
            }
            else if (target < current)
            {
                var release = current - target;
                foreach (var source in lineRows.GroupBy(x => x.WarehouseId).Select(g => (Warehouse: g.Key, Held: g.Sum(x => x.Quantity))).Where(x => x.Held > 0))
                {
                    var quantity = Math.Min(release, source.Held);
                    if (quantity <= 0) break;
                    movements.Add(new StockMovement(item.ProductSkuId, source.Warehouse, StockBuckets.Reserved, -quantity,
                        InventoryTransactionTypes.ReservationRelease, OrderItemId: item.OrderItemId));
                    release -= quantity;
                }
            }
        }

        if (movements.Count == 0) return;
        // Releases first, so the movements read naturally in the history; availability is checked on the net result.
        var ordered = movements.OrderBy(x => x.TransactionType == InventoryTransactionTypes.ReservationRelease ? 0 : 1).ToList();
        await ledger.PostAsync(ordered, new PostingReference(
            order.IsBulkOrder ? "bulk_order" : "order", order.OrderId, order.OrderNumber, OrderId: order.OrderId), settings, ct);
    }

    private async Task<Dictionary<(Guid ItemId, Guid? FulfillmentId), decimal>> DeductionTargetsAsync(Order order, CancellationToken ct)
    {
        var targets = new Dictionary<(Guid, Guid?), decimal>();
        if (!order.IsBulkOrder)
        {
            if (order.Status == OrderStatusCodes.Completed)
                foreach (var item in order.Items) targets[(item.OrderItemId, null)] = item.Quantity;
            return targets;
        }

        var fulfillments = order.Fulfillments.Count > 0 ? order.Fulfillments.ToList() : await inventory.GetFulfillmentsAsync(order.OrderId, ct);
        foreach (var fulfillment in fulfillments.Where(x => x.Status != OrderFulfillmentStatuses.Cancelled))
            foreach (var line in fulfillment.Items.Where(x => x.FulfilledQuantity > 0))
                targets[(line.OrderItemId, fulfillment.OrderFulfillmentId)] = line.FulfilledQuantity;
        return targets;
    }

    private static Guid? ReservedWarehouse(IEnumerable<OrderLineLedger> rows, Guid itemId) =>
        rows.Where(x => x.OrderItemId == itemId && x.StockBucket == StockBuckets.Reserved)
            .GroupBy(x => x.WarehouseId)
            .Select(g => (Warehouse: g.Key, Held: g.Sum(x => x.Quantity)))
            .Where(x => x.Held > 0)
            .OrderByDescending(x => x.Held)
            .Select(x => (Guid?)x.Warehouse)
            .FirstOrDefault();
}
