using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Inventory;
using Vyapar.Application.Returns;
using Vyapar.Domain.Entities.Inventory;
using Vyapar.Domain.Entities.Returns;

namespace Vyapar.Api.Modules.Inventory;

/// <summary>
/// Posts a completed return's stock dispositions to the default warehouse, linked to the return:
/// good units go back to sellable stock, damaged and defective units are kept in their own buckets, and units sent
/// to the supplier are received as defective and immediately written out as a supplier return (so stock is reduced
/// and the movement is still visible). Shops without inventory record <c>not_tracked</c>.
/// </summary>
public sealed class InventoryReturnGateway(IInventoryRepository inventory, InventoryContext context, InventoryLedger ledger)
    : IReturnInventoryGateway
{
    public async Task<string> ApplyAsync(SalesReturn salesReturn, bool inventoryEnabled, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(salesReturn);
        if (!inventoryEnabled) return ReturnInventoryStatuses.NotTracked;
        if (await inventory.HasReturnPostingsAsync(salesReturn.SalesReturnId, cancellationToken)) return ReturnInventoryStatuses.Applied;
        var settings = await context.RequireEnabledAsync(cancellationToken);
        var warehouse = await context.DefaultWarehouseAsync(settings, cancellationToken);
        var skus = salesReturn.Items.ToDictionary(x => x.SalesReturnItemId, x => x.ProductSkuId);
        var movements = new List<StockMovement>();
        foreach (var disposition in salesReturn.Dispositions)
        {
            var sku = skus[disposition.SalesReturnItemId];
            var remarks = $"{ReturnSupportLabel(disposition.Condition)}{(disposition.Location is null ? "" : " · " + disposition.Location)}";
            switch (disposition.Condition)
            {
                case ReturnStockConditions.Good:
                    movements.Add(new StockMovement(sku, warehouse, StockBuckets.OnHand, disposition.Quantity, InventoryTransactionTypes.CustomerReturn, Remarks: remarks));
                    break;
                case ReturnStockConditions.Damaged:
                    movements.Add(new StockMovement(sku, warehouse, StockBuckets.Damaged, disposition.Quantity, InventoryTransactionTypes.CustomerReturn, Remarks: remarks));
                    break;
                case ReturnStockConditions.Defective:
                    movements.Add(new StockMovement(sku, warehouse, StockBuckets.Defective, disposition.Quantity, InventoryTransactionTypes.CustomerReturn, Remarks: remarks));
                    break;
                case ReturnStockConditions.SupplierReturn:
                    movements.Add(new StockMovement(sku, warehouse, StockBuckets.Defective, disposition.Quantity, InventoryTransactionTypes.CustomerReturn, Remarks: remarks));
                    movements.Add(new StockMovement(sku, warehouse, StockBuckets.Defective, -disposition.Quantity, InventoryTransactionTypes.SupplierReturn, Remarks: "Sent back to the supplier"));
                    break;
                default:
                    throw new InvalidOperationException($"Unknown stock condition '{disposition.Condition}'.");
            }
        }

        await ledger.PostAsync(movements, new PostingReference(
            "sales_return", salesReturn.SalesReturnId, salesReturn.ReturnNumber, SalesReturnId: salesReturn.SalesReturnId), settings, cancellationToken);
        return ReturnInventoryStatuses.Applied;
    }

    private static string ReturnSupportLabel(string condition) => "Returned " + condition.Replace('_', ' ');
}
