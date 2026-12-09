using Vyapar.Domain.Entities.Inventory;

namespace Vyapar.Application.Inventory;

/// <summary>
/// Cost replay used by the inventory valuation screen and the valuation report: values good (on-hand) stock by
/// replaying the immutable ledger in posting order, under FIFO and weighted average at the same time.
/// <list type="bullet">
/// <item>Receipts carry their own cost snapshot (stock-in, opening stock, costed adjustments).</item>
/// <item>Receipts without a cost (customer returns, uncosted increases) come in at the warehouse's current average
/// cost, falling back to the SKU's last known cost.</item>
/// <item>Issues consume the oldest layers (FIFO) or the running average (weighted average).</item>
/// <item>A transfer carries the cost that left the source into the destination.</item>
/// </list>
/// </summary>
public static class StockValuation
{
    /// <summary>Replays on-hand movements; public for unit testing of the cost rules.</summary>
    public static Dictionary<StockKey, Position> Replay(IReadOnlyList<ValuationEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var positions = new Dictionary<StockKey, Position>();
        var lastCost = new Dictionary<Guid, decimal>();
        // Within one posting, issues are processed before receipts so a transfer's cost is known when it arrives.
        foreach (var movement in entries.GroupBy(x => x.MovementId).OrderBy(g => g.Min(x => x.SequenceNumber)))
        {
            var carried = new Dictionary<Guid, (decimal Fifo, decimal Average, decimal Quantity)>();
            foreach (var entry in movement.OrderBy(x => x.Quantity > 0 ? 1 : 0).ThenBy(x => x.SequenceNumber))
            {
                var key = new StockKey(entry.ProductSkuId, entry.WarehouseId);
                if (!positions.TryGetValue(key, out var position)) positions[key] = position = new Position();
                if (entry.Quantity < 0)
                {
                    var (fifoCost, averageCost) = position.Issue(-entry.Quantity, lastCost.GetValueOrDefault(entry.ProductSkuId));
                    if (entry.TransactionType == InventoryTransactionTypes.WarehouseTransfer)
                    {
                        var c = carried.GetValueOrDefault(entry.ProductSkuId);
                        carried[entry.ProductSkuId] = (c.Fifo + fifoCost, c.Average + averageCost, c.Quantity - entry.Quantity);
                    }
                }
                else
                {
                    decimal fifoUnit, averageUnit;
                    if (entry.UnitCost is decimal cost)
                    {
                        fifoUnit = averageUnit = cost;
                        lastCost[entry.ProductSkuId] = cost;
                    }
                    else if (entry.TransactionType == InventoryTransactionTypes.WarehouseTransfer
                        && carried.TryGetValue(entry.ProductSkuId, out var c) && c.Quantity > 0)
                    {
                        fifoUnit = c.Fifo / c.Quantity;
                        averageUnit = c.Average / c.Quantity;
                    }
                    else
                    {
                        fifoUnit = averageUnit = position.AverageUnitCost ?? lastCost.GetValueOrDefault(entry.ProductSkuId);
                    }
                    position.Receive(entry.Quantity, fifoUnit, averageUnit);
                }
            }
        }
        return positions;
    }

    public static decimal Money(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);

    /// <summary>Running cost state of one SKU in one warehouse.</summary>
    public sealed class Position
    {
        private readonly LinkedList<(decimal Quantity, decimal UnitCost)> layers = new();
        private decimal? lastIssueCost;

        public decimal Quantity { get; private set; }
        public decimal AverageValue { get; private set; }

        /// <summary>Remaining layers at their own cost; a negative quantity is valued at the last cost issued.</summary>
        public decimal FifoValue => layers.Sum(x => x.Quantity * x.UnitCost) + Math.Min(0, Quantity) * (lastIssueCost ?? 0);

        public decimal? AverageUnitCost => Quantity > 0 ? AverageValue / Quantity : null;

        /// <summary>Removes quantity; returns the cost removed under each method.</summary>
        public (decimal Fifo, decimal Average) Issue(decimal quantity, decimal fallbackCost)
        {
            var averageUnit = AverageUnitCost ?? lastIssueCost ?? fallbackCost;
            var averageCost = quantity * averageUnit;
            AverageValue = Quantity - quantity > 0 ? AverageValue - averageCost : (Quantity - quantity) * averageUnit;

            var remaining = quantity;
            decimal fifoCost = 0;
            while (remaining > 0 && layers.First is { } first)
            {
                var take = Math.Min(remaining, first.Value.Quantity);
                fifoCost += take * first.Value.UnitCost;
                lastIssueCost = first.Value.UnitCost;
                remaining -= take;
                if (take == first.Value.Quantity) layers.RemoveFirst();
                else first.Value = (first.Value.Quantity - take, first.Value.UnitCost);
            }
            // Selling below zero (negative stock allowed) is costed at the last known cost.
            fifoCost += remaining * (lastIssueCost ?? averageUnit);
            if (remaining > 0) lastIssueCost ??= averageUnit;
            Quantity -= quantity;
            return (fifoCost, averageCost);
        }

        public void Receive(decimal quantity, decimal fifoUnitCost, decimal averageUnitCost)
        {
            AverageValue = Quantity >= 0 ? AverageValue + quantity * averageUnitCost : (Quantity + quantity) * averageUnitCost;
            var deficit = Math.Max(0, -Quantity);
            var layered = quantity - Math.Min(deficit, quantity);
            if (layered > 0) layers.AddLast((layered, fifoUnitCost));
            Quantity += quantity;
            lastIssueCost ??= fifoUnitCost;
        }
    }
}
