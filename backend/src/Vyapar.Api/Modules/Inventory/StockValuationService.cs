using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Inventory.DTOs;
using Vyapar.Application.Inventory;
using Vyapar.Domain.Entities.Inventory;

namespace Vyapar.Api.Modules.Inventory;

/// <summary>
/// Values good (on-hand) stock at cost by replaying the immutable ledger in posting order, so any past date can be
/// valued and results never drift. Both methods are computed; the shop's configured method is the headline value.
/// <list type="bullet">
/// <item>Receipts carry their own cost snapshot (stock-in, opening stock, costed adjustments).</item>
/// <item>Receipts without a cost (customer returns, uncosted increases) come in at the warehouse's current average
/// cost, falling back to the SKU's last known cost.</item>
/// <item>Issues consume the oldest layers (FIFO) or the running average (weighted average).</item>
/// <item>A transfer carries the cost that left the source into the destination.</item>
/// <item>Damaged and defective stock is not valued: moving stock there issues it from good stock.</item>
/// </list>
/// Sales prices never enter valuation.
/// </summary>
public sealed class StockValuationService(IInventoryRepository inventory, InventoryContext context, PermissionGuard guard)
{
    public async Task<ValuationResponse> GetAsync(ValuationRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.InventoryValuationView, ct);
        var settings = await context.SettingsAsync(ct);
        var asOf = request.AsOf ?? context.Today(settings);
        var entries = await inventory.GetValuationEntriesAsync(request.WarehouseId, asOf, ct);
        var positions = StockValuation.Replay(entries)
            .Where(x => request.WarehouseId is null || x.Key.WarehouseId == request.WarehouseId)
            .Where(x => x.Value.Quantity != 0)
            .ToList();
        var skus = await inventory.GetSkusAsync(positions.Select(x => x.Key.ProductSkuId).Distinct().ToList(), ct);
        var warehouses = (await inventory.GetWarehousesAsync(true, ct)).ToDictionary(x => x.WarehouseId, x => x.WarehouseName);
        var fifo = settings.StockValuationMethod == StockValuationMethods.Fifo;
        var rows = positions.Select(x =>
        {
            var fifoValue = Money(x.Value.FifoValue);
            var averageValue = Money(x.Value.AverageValue);
            var value = fifo ? fifoValue : averageValue;
            return new ValuationRowResponse(
                x.Key.ProductSkuId, skus.GetValueOrDefault(x.Key.ProductSkuId)?.ProductName, skus.GetValueOrDefault(x.Key.ProductSkuId)?.SkuCode,
                x.Key.WarehouseId, warehouses.GetValueOrDefault(x.Key.WarehouseId), x.Value.Quantity, fifoValue, averageValue, value,
                x.Value.Quantity == 0 ? 0 : decimal.Round(value / x.Value.Quantity, 4, MidpointRounding.AwayFromZero));
        }).OrderBy(x => x.ProductName).ThenBy(x => x.SkuCode).ThenBy(x => x.WarehouseName).ToList();
        return new ValuationResponse(settings.StockValuationMethod, asOf, request.WarehouseId,
            rows.Sum(x => x.Quantity), rows.Sum(x => x.Value), rows.Sum(x => x.FifoValue), rows.Sum(x => x.WeightedAverageValue), rows);
    }

    private static decimal Money(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
}
