using Microsoft.EntityFrameworkCore;
using Vyapar.Application.Inventory;
using Vyapar.Application.Reports;
using Vyapar.Domain.Entities.Inventory;

namespace Vyapar.Infrastructure.Reporting;

/// <summary>
/// Inventory reports read the stock rows and the append-only ledger (the API only offers them when the shop tracks
/// inventory). Available = on hand − reserved; total = on hand + damaged + defective. Valuation replays the ledger
/// with <see cref="StockValuation"/>, exactly as the inventory valuation screen does.
/// </summary>
public sealed partial class ReportEngine
{
    public sealed class StockRow
    {
        public Guid ProductSkuId { get; init; }
        public string SkuCode { get; init; } = string.Empty;
        public string ProductName { get; init; } = string.Empty;
        public Guid WarehouseId { get; init; }
        public string WarehouseName { get; init; } = string.Empty;
        public decimal OnHand { get; init; }
        public decimal Reserved { get; init; }
        public decimal Available { get; init; }
        public decimal Damaged { get; init; }
        public decimal Defective { get; init; }
        public decimal Total { get; init; }
        public decimal? Minimum { get; init; }
        public string StockStatus { get; init; } = string.Empty;
    }

    public sealed class WarehouseStockRow
    {
        public Guid WarehouseId { get; init; }
        public string WarehouseName { get; init; } = string.Empty;
        public int Skus { get; init; }
        public decimal OnHand { get; init; }
        public decimal Reserved { get; init; }
        public decimal Available { get; init; }
        public decimal Damaged { get; init; }
        public decimal Defective { get; init; }
        public decimal Total { get; init; }
        public int LowStock { get; init; }
    }

    public sealed class MovementRow
    {
        public long SequenceNumber { get; init; }
        public DateOnly TransactionDate { get; init; }
        public string TransactionType { get; init; } = string.Empty;
        public string StockBucket { get; init; } = string.Empty;
        public string SkuCode { get; init; } = string.Empty;
        public string WarehouseName { get; init; } = string.Empty;
        public decimal Quantity { get; init; }
        public decimal PreviousQuantity { get; init; }
        public decimal UpdatedQuantity { get; init; }
        public decimal? UnitCost { get; init; }
        public string? ReferenceNumber { get; init; }
        public string? Remarks { get; init; }
        public string? CreatedBy { get; init; }
    }

    public sealed class ValuationReportRow
    {
        public Guid ProductSkuId { get; init; }
        public string SkuCode { get; init; } = string.Empty;
        public string ProductName { get; init; } = string.Empty;
        public string WarehouseName { get; init; } = string.Empty;
        public decimal Quantity { get; init; }
        public decimal UnitCost { get; init; }
        public decimal FifoValue { get; init; }
        public decimal WeightedAverageValue { get; init; }
        public decimal Value { get; init; }
    }

    public sealed class AdjustmentRow
    {
        public string AdjustmentNumber { get; init; } = string.Empty;
        public DateTimeOffset RequestedAt { get; init; }
        public string SkuCode { get; init; } = string.Empty;
        public string WarehouseName { get; init; } = string.Empty;
        public string AdjustmentType { get; init; } = string.Empty;
        public string StockBucket { get; init; } = string.Empty;
        public decimal? Quantity { get; init; }
        public decimal? CountedQuantity { get; init; }
        public decimal? AppliedChange { get; init; }
        public string Reason { get; init; } = string.Empty;
        public string Status { get; init; } = string.Empty;
        public string? RequestedBy { get; init; }
        public string? DecidedBy { get; init; }
    }

    private static ReportColumn[] StockColumns() =>
        [Text("skuCode", "SKU"), Text("productName", "Product"), Text("warehouseName", "Warehouse"), Qty("available", "Available"),
         Qty("reserved", "Reserved"), Qty("onHand", "On hand"), Qty("damaged", "Damaged"), Qty("defective", "Defective"),
         Qty("total", "Total"), Qty("minimum", "Minimum", total: false), Status("stockStatus", "Status")];

    private void RegisterInventory()
    {
        string[] stockFilters = [F.Warehouse, F.Product, F.Sku, F.Category];
        Add("inventory.stock", ReportAreas.Inventory, "Current stock", "Stock per SKU and warehouse right now.",
            stockFilters, ReportDefaultRanges.None, "skuCode", false, null, StockColumns(),
            (info, q, ct) => Table(info, q, Stock(q), ct), "Available = on hand − reserved. Total = on hand + damaged + defective.");

        Add("inventory.warehouses", ReportAreas.Inventory, "Warehouse-wise stock", "Stock totals per warehouse right now.",
            [F.Warehouse, F.Category], ReportDefaultRanges.None, "warehouseName", false, Bar("warehouseName", "available"),
            [Text("warehouseName", "Warehouse"), Count("skus", "SKUs"), Qty("available", "Available"), Qty("reserved", "Reserved"),
             Qty("onHand", "On hand"), Qty("damaged", "Damaged"), Qty("defective", "Defective"), Qty("total", "Total"),
             Count("lowStock", "Low-stock SKUs")],
            (info, q, ct) => Table(info, q, WarehouseStock(q), ct));

        Add("inventory.low_stock", ReportAreas.Inventory, "Low-stock items",
            "SKUs whose available stock is at or below their minimum level.", stockFilters, ReportDefaultRanges.None,
            "available", false, null, StockColumns(), (info, q, ct) => Table(info, q, Stock(q, "low"), ct));

        Add("inventory.damaged", ReportAreas.Inventory, "Damaged and defective stock",
            "Stock kept apart as damaged or defective (not sellable).", stockFilters, ReportDefaultRanges.None,
            "damaged", true, Bar("skuCode", "damaged", "defective"), StockColumns(), (info, q, ct) => Table(info, q, Stock(q, "damaged"), ct));

        Add("inventory.movements", ReportAreas.Inventory, "Stock movement history",
            "Every stock movement in the period with the quantity before and after.",
            [F.Dates, F.Warehouse, F.Product, F.Sku, F.Status], ReportDefaultRanges.Month, "sequenceNumber", true, null,
            [Count("sequenceNumber", "#", total: false), Date("transactionDate", "Date"), Status("transactionType", "Type"),
             Status("stockBucket", "Stock"), Text("skuCode", "SKU"), Text("warehouseName", "Warehouse"),
             Qty("quantity", "Change", total: false), Qty("previousQuantity", "Before", total: false), Qty("updatedQuantity", "After", total: false),
             Money("unitCost", "Unit cost", total: false), Text("referenceNumber", "Reference"), Text("createdBy", "By")],
            (info, q, ct) => Table(info, q, Movements(q), ct), "Status filters by transaction type.");

        Add("inventory.valuation", ReportAreas.Inventory, "Inventory valuation",
            "Sellable stock at cost as of the end date, by FIFO and weighted average. Value uses the shop's method.",
            [F.Dates, F.Warehouse, F.Product, F.Sku], ReportDefaultRanges.None, "value", true, Bar("skuCode", "value"),
            [Text("skuCode", "SKU"), Text("productName", "Product"), Text("warehouseName", "Warehouse"), Qty("quantity", "Quantity"),
             Money("unitCost", "Unit cost", total: false), Money("fifoValue", "FIFO value"), Money("weightedAverageValue", "Weighted avg. value"),
             Money("value", "Value")],
            async (info, q, ct) => InMemory(info, q, await ValuationAsync(q, ct)),
            "Valued as of the end date (today when none is given). Damaged and defective stock is not valued.");

        Add("inventory.adjustments", ReportAreas.Inventory, "Stock adjustment history",
            "Adjustments requested in the period with their approval outcome.",
            [F.Dates, F.Warehouse, F.Product, F.Sku, F.Status], ReportDefaultRanges.Month, "requestedAt", true, null,
            [Text("adjustmentNumber", "Adjustment"), Stamp("requestedAt", "Requested"), Text("skuCode", "SKU"),
             Text("warehouseName", "Warehouse"), Status("adjustmentType", "Type"), Status("stockBucket", "Stock"),
             Qty("quantity", "Quantity", total: false), Qty("countedQuantity", "Counted", total: false), Qty("appliedChange", "Applied change"),
             Text("reason", "Reason"), Status("status", "Status"), Text("requestedBy", "Requested by"), Text("decidedBy", "Decided by")],
            (info, q, ct) => Table(info, q, Adjustments(q), ct));
    }

    private IQueryable<StockRow> Stock(ReportQuery q, string? only = null)
    {
        var stock =
            from row in db.InventoryStock.IgnoreQueryFilters()
            where row.TenantId == q.TenantId && row.ShopId == q.ShopId
            join sku in db.ProductSkus.IgnoreQueryFilters() on row.ProductSkuId equals sku.ProductSkuId
            join product in db.Products.IgnoreQueryFilters() on sku.ProductId equals product.ProductId
            join warehouse in db.Warehouses.IgnoreQueryFilters() on row.WarehouseId equals warehouse.WarehouseId
            select new { row, sku, product, warehouse };
        if (q.WarehouseId is Guid warehouseId) stock = stock.Where(x => x.row.WarehouseId == warehouseId);
        if (q.ProductId is Guid productId) stock = stock.Where(x => x.product.ProductId == productId);
        if (q.ProductSkuId is Guid skuId) stock = stock.Where(x => x.sku.ProductSkuId == skuId);
        if (q.CategoryId is Guid categoryId) stock = stock.Where(x => x.product.ProductCategoryId == categoryId);
        stock = only switch
        {
            "low" => stock.Where(x => x.row.MinimumQuantity != null && x.row.OnHandQuantity - x.row.ReservedQuantity <= x.row.MinimumQuantity),
            "damaged" => stock.Where(x => x.row.DamagedQuantity != 0 || x.row.DefectiveQuantity != 0),
            _ => stock.Where(x => x.row.OnHandQuantity != 0 || x.row.ReservedQuantity != 0 || x.row.DamagedQuantity != 0
                || x.row.DefectiveQuantity != 0 || x.row.MinimumQuantity != null),
        };
        return stock.Select(x => new StockRow
        {
            ProductSkuId = x.sku.ProductSkuId,
            SkuCode = x.sku.SkuCode,
            ProductName = x.product.ProductName,
            WarehouseId = x.warehouse.WarehouseId,
            WarehouseName = x.warehouse.WarehouseName,
            OnHand = x.row.OnHandQuantity,
            Reserved = x.row.ReservedQuantity,
            Available = x.row.OnHandQuantity - x.row.ReservedQuantity,
            Damaged = x.row.DamagedQuantity,
            Defective = x.row.DefectiveQuantity,
            Total = x.row.OnHandQuantity + x.row.DamagedQuantity + x.row.DefectiveQuantity,
            Minimum = x.row.MinimumQuantity,
            StockStatus = x.row.OnHandQuantity - x.row.ReservedQuantity < 0 ? "negative"
                : x.row.MinimumQuantity != null && x.row.OnHandQuantity - x.row.ReservedQuantity <= x.row.MinimumQuantity ? "low" : "ok",
        });
    }

    private IQueryable<WarehouseStockRow> WarehouseStock(ReportQuery q)
    {
        var stock =
            from row in db.InventoryStock.IgnoreQueryFilters()
            where row.TenantId == q.TenantId && row.ShopId == q.ShopId
            join warehouse in db.Warehouses.IgnoreQueryFilters() on row.WarehouseId equals warehouse.WarehouseId
            select new { row, warehouse };
        if (q.WarehouseId is Guid warehouseId) stock = stock.Where(x => x.row.WarehouseId == warehouseId);
        if (q.CategoryId is Guid categoryId)
            stock = stock.Where(x => db.ProductSkus.IgnoreQueryFilters().Any(s => s.ProductSkuId == x.row.ProductSkuId
                && db.Products.IgnoreQueryFilters().Any(p => p.ProductId == s.ProductId && p.ProductCategoryId == categoryId)));
        return stock.GroupBy(x => new { x.warehouse.WarehouseId, x.warehouse.WarehouseName }).Select(g => new WarehouseStockRow
        {
            WarehouseId = g.Key.WarehouseId,
            WarehouseName = g.Key.WarehouseName,
            Skus = g.Count(x => x.row.OnHandQuantity != 0 || x.row.DamagedQuantity != 0 || x.row.DefectiveQuantity != 0),
            OnHand = g.Sum(x => x.row.OnHandQuantity),
            Reserved = g.Sum(x => x.row.ReservedQuantity),
            Available = g.Sum(x => x.row.OnHandQuantity - x.row.ReservedQuantity),
            Damaged = g.Sum(x => x.row.DamagedQuantity),
            Defective = g.Sum(x => x.row.DefectiveQuantity),
            Total = g.Sum(x => x.row.OnHandQuantity + x.row.DamagedQuantity + x.row.DefectiveQuantity),
            LowStock = g.Count(x => x.row.MinimumQuantity != null && x.row.OnHandQuantity - x.row.ReservedQuantity <= x.row.MinimumQuantity),
        });
    }

    private IQueryable<MovementRow> Movements(ReportQuery q)
    {
        var movements =
            from t in db.InventoryTransactions.IgnoreQueryFilters()
            where t.TenantId == q.TenantId && t.ShopId == q.ShopId
            join sku in db.ProductSkus.IgnoreQueryFilters() on t.ProductSkuId equals sku.ProductSkuId
            join warehouse in db.Warehouses.IgnoreQueryFilters() on t.WarehouseId equals warehouse.WarehouseId
            select new { t, sku, warehouse };
        if (q.From is DateOnly from) movements = movements.Where(x => x.t.TransactionDate >= from);
        if (q.To is DateOnly to) movements = movements.Where(x => x.t.TransactionDate <= to);
        if (q.WarehouseId is Guid warehouseId) movements = movements.Where(x => x.t.WarehouseId == warehouseId);
        if (q.ProductId is Guid productId) movements = movements.Where(x => x.sku.ProductId == productId);
        if (q.ProductSkuId is Guid skuId) movements = movements.Where(x => x.t.ProductSkuId == skuId);
        if (!string.IsNullOrWhiteSpace(q.Status)) movements = movements.Where(x => x.t.TransactionType == q.Status);
        return movements.Select(x => new MovementRow
        {
            SequenceNumber = x.t.SequenceNumber,
            TransactionDate = x.t.TransactionDate,
            TransactionType = x.t.TransactionType,
            StockBucket = x.t.StockBucket,
            SkuCode = x.sku.SkuCode,
            WarehouseName = x.warehouse.WarehouseName,
            Quantity = x.t.Quantity,
            PreviousQuantity = x.t.PreviousQuantity,
            UpdatedQuantity = x.t.UpdatedQuantity,
            UnitCost = x.t.UnitCost,
            ReferenceNumber = x.t.ReferenceNumber,
            Remarks = x.t.Remarks,
            CreatedBy = db.Users.IgnoreQueryFilters().Where(un => un.UserId == x.t.CreatedByUserId).Select(un => un.FullName).FirstOrDefault(),
        });
    }

    private async Task<List<ValuationReportRow>> ValuationAsync(ReportQuery q, CancellationToken ct)
    {
        var asOf = q.To ?? q.Today;
        // The whole shop history is replayed: transfers carry cost between warehouses.
        var entries = await db.InventoryTransactions.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.TenantId == q.TenantId && x.ShopId == q.ShopId && x.StockBucket == StockBuckets.OnHand && x.TransactionDate <= asOf)
            .OrderBy(x => x.SequenceNumber)
            .Select(x => new ValuationEntry(x.SequenceNumber, x.ProductSkuId, x.WarehouseId, x.TransactionType, x.Quantity, x.UnitCost,
                x.MovementId, x.TransactionDate))
            .ToListAsync(ct);
        var positions = StockValuation.Replay(entries)
            .Where(x => x.Value.Quantity != 0)
            .Where(x => q.WarehouseId is null || x.Key.WarehouseId == q.WarehouseId)
            .Where(x => q.ProductSkuId is null || x.Key.ProductSkuId == q.ProductSkuId)
            .ToList();
        var skuIds = positions.Select(x => x.Key.ProductSkuId).Distinct().ToList();
        var skus = await (
            from sku in db.ProductSkus.IgnoreQueryFilters()
            where skuIds.Contains(sku.ProductSkuId)
            join product in db.Products.IgnoreQueryFilters() on sku.ProductId equals product.ProductId
            select new { sku.ProductSkuId, sku.SkuCode, product.ProductId, product.ProductName })
            .ToDictionaryAsync(x => x.ProductSkuId, ct);
        var warehouses = await db.Warehouses.IgnoreQueryFilters()
            .Where(x => x.TenantId == q.TenantId && x.ShopId == q.ShopId)
            .ToDictionaryAsync(x => x.WarehouseId, x => x.WarehouseName, ct);
        var fifo = (q.ValuationMethod ?? StockValuationMethods.WeightedAverage) == StockValuationMethods.Fifo;
        return positions
            .Where(x => q.ProductId is null || skus.GetValueOrDefault(x.Key.ProductSkuId)?.ProductId == q.ProductId)
            .Select(x =>
            {
                var fifoValue = StockValuation.Money(x.Value.FifoValue);
                var averageValue = StockValuation.Money(x.Value.AverageValue);
                var value = fifo ? fifoValue : averageValue;
                var sku = skus.GetValueOrDefault(x.Key.ProductSkuId);
                return new ValuationReportRow
                {
                    ProductSkuId = x.Key.ProductSkuId,
                    SkuCode = sku?.SkuCode ?? string.Empty,
                    ProductName = sku?.ProductName ?? string.Empty,
                    WarehouseName = warehouses.GetValueOrDefault(x.Key.WarehouseId) ?? string.Empty,
                    Quantity = x.Value.Quantity,
                    UnitCost = decimal.Round(value / x.Value.Quantity, 4, MidpointRounding.AwayFromZero),
                    FifoValue = fifoValue,
                    WeightedAverageValue = averageValue,
                    Value = value,
                };
            }).ToList();
    }

    private IQueryable<AdjustmentRow> Adjustments(ReportQuery q)
    {
        var adjustments =
            from a in db.InventoryAdjustments.IgnoreQueryFilters()
            where a.TenantId == q.TenantId && a.ShopId == q.ShopId
            join sku in db.ProductSkus.IgnoreQueryFilters() on a.ProductSkuId equals sku.ProductSkuId
            join warehouse in db.Warehouses.IgnoreQueryFilters() on a.WarehouseId equals warehouse.WarehouseId
            select new { a, sku, warehouse };
        if (q.FromUtc is DateTimeOffset from) adjustments = adjustments.Where(x => x.a.RequestedAt >= from);
        if (q.ToUtc is DateTimeOffset to) adjustments = adjustments.Where(x => x.a.RequestedAt < to);
        if (q.WarehouseId is Guid warehouseId) adjustments = adjustments.Where(x => x.a.WarehouseId == warehouseId);
        if (q.ProductId is Guid productId) adjustments = adjustments.Where(x => x.sku.ProductId == productId);
        if (q.ProductSkuId is Guid skuId) adjustments = adjustments.Where(x => x.a.ProductSkuId == skuId);
        if (!string.IsNullOrWhiteSpace(q.Status)) adjustments = adjustments.Where(x => x.a.Status == q.Status);
        return adjustments.Select(x => new AdjustmentRow
        {
            AdjustmentNumber = x.a.AdjustmentNumber,
            RequestedAt = x.a.RequestedAt,
            SkuCode = x.sku.SkuCode,
            WarehouseName = x.warehouse.WarehouseName,
            AdjustmentType = x.a.AdjustmentType,
            StockBucket = x.a.StockBucket,
            Quantity = x.a.Quantity,
            CountedQuantity = x.a.CountedQuantity,
            AppliedChange = x.a.AppliedQuantityChange,
            Reason = x.a.Reason,
            Status = x.a.Status,
            RequestedBy = db.Users.IgnoreQueryFilters().Where(un => un.UserId == x.a.RequestedByUserId).Select(un => un.FullName).FirstOrDefault(),
            DecidedBy = x.a.DecidedByUserId == null ? null : db.Users.IgnoreQueryFilters().Where(un => un.UserId == x.a.DecidedByUserId.Value).Select(un => un.FullName).FirstOrDefault(),
        });
    }
}
