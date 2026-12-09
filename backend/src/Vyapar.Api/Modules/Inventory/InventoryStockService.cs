using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Inventory.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Common.Models;
using Vyapar.Application.Inventory;
using Vyapar.Domain.Entities.Inventory;

namespace Vyapar.Api.Modules.Inventory;

/// <summary>Stock overview, stock received (opening stock and stock-in), low-stock thresholds and the dashboard.</summary>
public sealed class InventoryStockService(
    IInventoryRepository inventory,
    InventoryContext context,
    InventoryLedger ledger,
    InventorySupport support,
    PermissionGuard guard)
{
    public async Task<PagedResult<StockResponse>> SearchAsync(StockListRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.InventoryView, ct);
        var (items, total) = await inventory.SearchStockAsync(new StockSearchCriteria(
            request.WarehouseId, request.ProductSkuId, request.Search, request.LowStockOnly, request.InStockOnly, request.Page, request.PageSize), ct);
        return new PagedResult<StockResponse>(items.Select(InventorySupport.Map).ToList(), request.Page, request.PageSize, total);
    }

    public async Task<SkuStockResponse> GetForSkuAsync(Guid productSkuId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.InventoryView, ct);
        var sku = (await inventory.GetSkusAsync([productSkuId], ct)).GetValueOrDefault(productSkuId)
            ?? throw new ResourceNotFoundException("SKU not found.");
        var rows = (await inventory.GetStockForSkuAsync(productSkuId, ct)).Select(InventorySupport.Map).ToList();
        return new SkuStockResponse(sku.ProductSkuId, sku.ProductName, sku.SkuCode, sku.UnitName,
            rows.Sum(x => x.OnHandQuantity), rows.Sum(x => x.ReservedQuantity), rows.Sum(x => x.AvailableQuantity),
            rows.Sum(x => x.DamagedQuantity), rows.Sum(x => x.DefectiveQuantity), rows.Sum(x => x.TotalQuantity), rows);
    }

    /// <summary>Records opening stock or stock received, with the cost per unit kept for valuation.</summary>
    public async Task<StockInResponse> StockInAsync(StockInRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.InventoryStockIn, ct);
        if (request.Items.Count == 0) throw new RequestValidationException(nameof(request.Items), "Add at least one SKU.");
        if (request.Items.Select(x => x.ProductSkuId).Distinct().Count() != request.Items.Count)
            throw new RequestValidationException(nameof(request.Items), "List each SKU once.");
        if (request.Items.Any(x => !InventoryContext.ValidQuantity(x.Quantity)))
            throw new RequestValidationException(nameof(request.Items), "Enter positive quantities with at most 4 decimal places.");
        if (request.Items.Any(x => x.UnitCost < 0 || decimal.Round(x.UnitCost, 4) != x.UnitCost))
            throw new RequestValidationException(nameof(request.Items), "Enter a unit cost of zero or more, with at most 4 decimal places.");
        var type = request.TransactionType ?? InventoryTransactionTypes.StockIn;

        await using var transaction = await inventory.BeginTransactionAsync(ct);
        var settings = await context.RequireEnabledAsync(ct);
        var date = request.TransactionDate ?? context.Today(settings);
        if (date > context.Today(settings))
            throw new RequestValidationException(nameof(request.TransactionDate), "The date cannot be in the future.");
        await RequireActiveWarehouseAsync(request.WarehouseId, ct);
        await RequireSkusAsync(request.Items.Select(x => x.ProductSkuId).ToList(), ct);
        var referenceId = Guid.CreateVersion7();
        var posted = await ledger.PostAsync(
            request.Items.Select(x => new StockMovement(x.ProductSkuId, request.WarehouseId, StockBuckets.OnHand, x.Quantity, type, x.UnitCost)).ToList(),
            new PostingReference(type, referenceId, InventoryContext.Clean(request.ReferenceNumber), TransactionDate: date,
                Remarks: InventoryContext.Clean(request.Remarks)),
            settings, ct);
        await inventory.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new StockInResponse(referenceId, InventoryContext.Clean(request.ReferenceNumber), await support.MapAsync(posted, ct));
    }

    /// <summary>Sets or clears low-stock thresholds per SKU and warehouse (a threshold change is not a stock movement).</summary>
    public async Task<IReadOnlyList<StockResponse>> SetThresholdsAsync(ThresholdsRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.InventoryManage, ct);
        if (request.Items.Select(x => (x.ProductSkuId, x.WarehouseId)).Distinct().Count() != request.Items.Count)
            throw new RequestValidationException(nameof(request.Items), "List each SKU and warehouse once.");
        if (request.Items.Any(x => x.MinimumQuantity is decimal m && (m < 0 || decimal.Round(m, 4) != m)))
            throw new RequestValidationException(nameof(request.Items), "Enter thresholds of zero or more with at most 4 decimal places.");
        await using var transaction = await inventory.BeginTransactionAsync(ct);
        foreach (var warehouseId in request.Items.Select(x => x.WarehouseId).Distinct())
            _ = await inventory.GetWarehouseAsync(warehouseId, ct) ?? throw new ResourceNotFoundException("Warehouse not found.");
        await RequireSkusAsync(request.Items.Select(x => x.ProductSkuId).Distinct().ToList(), ct);
        var rows = await inventory.LockStockAsync(context.TenantId, context.ShopId,
            request.Items.Select(x => new StockKey(x.ProductSkuId, x.WarehouseId)).ToList(), ct);
        foreach (var item in request.Items)
        {
            var stock = rows[new StockKey(item.ProductSkuId, item.WarehouseId)];
            stock.MinimumQuantity = item.MinimumQuantity;
            stock.UpdatedAt = context.Now;
        }
        await inventory.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        var result = new List<StockResponse>();
        foreach (var skuId in request.Items.Select(x => x.ProductSkuId).Distinct())
            result.AddRange((await inventory.GetStockForSkuAsync(skuId, ct))
                .Where(x => request.Items.Any(i => i.ProductSkuId == skuId && i.WarehouseId == x.Stock.WarehouseId))
                .Select(InventorySupport.Map));
        return result;
    }

    public async Task<PagedResult<StockResponse>> LowStockAsync(Guid? warehouseId, int page, int pageSize, CancellationToken ct) =>
        await SearchAsync(new StockListRequest { WarehouseId = warehouseId, LowStockOnly = true, Page = page, PageSize = pageSize }, ct);

    public async Task<InventoryDashboardResponse> DashboardAsync(CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.InventoryView, ct);
        var settings = await context.SettingsAsync(ct);
        var totals = await inventory.GetStockTotalsAsync(ct);
        var low = await inventory.SearchStockAsync(new StockSearchCriteria(null, null, null, true, false, 1, 10), ct);
        var (_, pendingAdjustments) = await inventory.SearchAdjustmentsAsync(InventoryAdjustmentStatuses.PendingApproval, null, 1, 1, ct);
        var (_, pendingTransfers) = await inventory.SearchTransfersAsync(WarehouseTransferStatuses.Pending, null, 1, 1, ct);
        var (recent, _) = await inventory.SearchTransactionsAsync(new TransactionSearchCriteria(null, null, null, null, null, null, null, 1, 10), ct);
        return new InventoryDashboardResponse(
            settings.InventoryEnabled,
            (await inventory.GetWarehousesAsync(false, ct)).Count,
            totals.StockedSkus, totals.OnHand, totals.Reserved, totals.Damaged, totals.Defective,
            low.TotalCount, pendingAdjustments, pendingTransfers,
            low.Items.Select(InventorySupport.Map).ToList(),
            await support.MapAsync(recent, ct));
    }

    internal async Task<Warehouse> RequireActiveWarehouseAsync(Guid warehouseId, CancellationToken ct)
    {
        var warehouse = await inventory.GetWarehouseAsync(warehouseId, ct) ?? throw new ResourceNotFoundException("Warehouse not found.");
        if (!warehouse.IsActive)
            throw new BusinessRuleViolationException($"Warehouse {warehouse.WarehouseName} is inactive.", "warehouse_inactive");
        return warehouse;
    }

    internal async Task<Dictionary<Guid, SkuInfo>> RequireSkusAsync(IReadOnlyCollection<Guid> skuIds, CancellationToken ct)
    {
        var skus = await inventory.GetSkusAsync(skuIds, ct);
        if (skuIds.Any(id => !skus.ContainsKey(id))) throw new ResourceNotFoundException("SKU not found.");
        return skus;
    }
}
