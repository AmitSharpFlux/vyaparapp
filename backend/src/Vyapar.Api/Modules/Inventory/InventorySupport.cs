using Vyapar.Api.Modules.Inventory.DTOs;
using Vyapar.Application.Inventory;
using Vyapar.Domain.Entities.Inventory;

namespace Vyapar.Api.Modules.Inventory;

/// <summary>Response mapping shared by the inventory services.</summary>
public sealed class InventorySupport(IInventoryRepository inventory)
{
    public static StockResponse Map(StockRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var s = row.Stock;
        return new StockResponse(
            s.InventoryStockId, s.ProductSkuId, row.Sku.ProductId, row.Sku.ProductName, row.Sku.SkuCode, row.Sku.VariantName,
            row.Sku.PackagingName, row.Sku.UnitName, s.WarehouseId, row.WarehouseCode, row.WarehouseName,
            s.OnHandQuantity, s.ReservedQuantity, s.AvailableQuantity, s.DamagedQuantity, s.DefectiveQuantity, s.TotalQuantity,
            s.MinimumQuantity, s.MinimumQuantity is decimal minimum && s.AvailableQuantity <= minimum, s.UpdatedAt);
    }

    public static WarehouseResponse Map(Warehouse w, Guid? defaultWarehouseId)
    {
        ArgumentNullException.ThrowIfNull(w);
        return new WarehouseResponse(w.WarehouseId, w.WarehouseCode, w.WarehouseName, w.AddressLine1, w.AddressLine2, w.City, w.State,
            w.PostalCode, w.ContactName, w.ContactPhone, w.ContactEmail, w.IsActive, w.WarehouseId == defaultWarehouseId, w.CreatedAt, w.UpdatedAt);
    }

    public async Task<List<InventoryTransactionResponse>> MapAsync(IReadOnlyList<InventoryTransaction> rows, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var skus = await inventory.GetSkusAsync(rows.Select(x => x.ProductSkuId).Distinct().ToList(), ct);
        var warehouses = (await inventory.GetWarehousesAsync(true, ct)).ToDictionary(x => x.WarehouseId, x => x.WarehouseName);
        var users = await inventory.GetUserNamesAsync(rows.Select(x => x.CreatedByUserId).Distinct().ToList(), ct);
        return rows.Select(x => new InventoryTransactionResponse(
            x.InventoryTransactionId, x.SequenceNumber, x.ProductSkuId,
            skus.GetValueOrDefault(x.ProductSkuId)?.ProductName, skus.GetValueOrDefault(x.ProductSkuId)?.SkuCode,
            x.WarehouseId, warehouses.GetValueOrDefault(x.WarehouseId), x.TransactionType, x.StockBucket,
            x.Quantity, x.PreviousQuantity, x.UpdatedQuantity, x.UnitCost, x.ReferenceType, x.ReferenceId, x.ReferenceNumber,
            x.OrderId, x.SalesReturnId, x.WarehouseTransferId, x.InventoryAdjustmentId, x.TransactionDate, x.Remarks,
            x.CreatedByUserId, users.GetValueOrDefault(x.CreatedByUserId), x.CreatedAt)).ToList();
    }

    public async Task<List<StockAdjustmentResponse>> MapAsync(IReadOnlyList<InventoryAdjustment> rows, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var skus = await inventory.GetSkusAsync(rows.Select(x => x.ProductSkuId).Distinct().ToList(), ct);
        var warehouses = (await inventory.GetWarehousesAsync(true, ct)).ToDictionary(x => x.WarehouseId, x => x.WarehouseName);
        var users = await inventory.GetUserNamesAsync(
            rows.Select(x => x.RequestedByUserId).Concat(rows.Where(x => x.DecidedByUserId != null).Select(x => x.DecidedByUserId!.Value)).Distinct().ToList(), ct);
        return rows.Select(x => new StockAdjustmentResponse(
            x.InventoryAdjustmentId, x.AdjustmentNumber, x.WarehouseId, warehouses.GetValueOrDefault(x.WarehouseId),
            x.ProductSkuId, skus.GetValueOrDefault(x.ProductSkuId)?.ProductName, skus.GetValueOrDefault(x.ProductSkuId)?.SkuCode,
            x.AdjustmentType, x.StockBucket, x.Quantity, x.CountedQuantity, x.SystemQuantity, x.AppliedQuantityChange, x.UnitCost,
            x.Reason, x.Remarks, x.Status, x.RequiresApproval, x.RequestedByUserId, users.GetValueOrDefault(x.RequestedByUserId),
            x.RequestedAt, x.DecidedByUserId, x.DecidedByUserId is Guid d ? users.GetValueOrDefault(d) : null, x.DecidedAt,
            x.DecisionRemarks)).ToList();
    }

    public async Task<List<WarehouseTransferResponse>> MapAsync(IReadOnlyList<WarehouseTransfer> rows, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var skus = await inventory.GetSkusAsync(rows.SelectMany(x => x.Items).Select(x => x.ProductSkuId).Distinct().ToList(), ct);
        var warehouses = (await inventory.GetWarehousesAsync(true, ct)).ToDictionary(x => x.WarehouseId, x => x.WarehouseName);
        var userIds = rows.Select(x => x.CreatedByUserId)
            .Concat(rows.Where(x => x.CompletedByUserId != null).Select(x => x.CompletedByUserId!.Value))
            .Concat(rows.Where(x => x.CancelledByUserId != null).Select(x => x.CancelledByUserId!.Value))
            .Distinct().ToList();
        var users = await inventory.GetUserNamesAsync(userIds, ct);
        return rows.Select(x => new WarehouseTransferResponse(
            x.WarehouseTransferId, x.TransferNumber, x.SourceWarehouseId, warehouses.GetValueOrDefault(x.SourceWarehouseId),
            x.DestinationWarehouseId, warehouses.GetValueOrDefault(x.DestinationWarehouseId), x.TransferDate, x.Status, x.Notes,
            x.CreatedByUserId, users.GetValueOrDefault(x.CreatedByUserId), x.CreatedAt,
            x.CompletedByUserId, x.CompletedByUserId is Guid c ? users.GetValueOrDefault(c) : null, x.CompletedAt,
            x.CancelledByUserId, x.CancelledByUserId is Guid k ? users.GetValueOrDefault(k) : null, x.CancelledAt, x.CancellationReason,
            x.Items.OrderBy(i => i.CreatedAt).Select(i => new TransferItemResponse(
                i.WarehouseTransferItemId, i.ProductSkuId, skus.GetValueOrDefault(i.ProductSkuId)?.ProductName,
                skus.GetValueOrDefault(i.ProductSkuId)?.SkuCode, skus.GetValueOrDefault(i.ProductSkuId)?.UnitName, i.Quantity)).ToList()))
            .ToList();
    }
}
