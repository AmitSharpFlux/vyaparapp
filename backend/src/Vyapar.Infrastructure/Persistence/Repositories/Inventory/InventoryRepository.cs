using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Inventory;
using Vyapar.Domain.Entities.Inventory;
using Vyapar.Domain.Entities.Products;
using Vyapar.Domain.Entities.Shops;

namespace Vyapar.Infrastructure.Persistence.Repositories.Inventory;

public sealed class InventoryRepository(VyaparDbContext db) : IInventoryRepository
{
    private static readonly Dictionary<string, (string Message, string Code)> UniqueViolations = new(StringComparer.Ordinal)
    {
        ["ux_warehouses_shop_code"] = ("Another warehouse already uses this code.", "duplicate_warehouse_code"),
        ["ux_inventory_adjustments_shop_number"] = ("This adjustment number is already used. Try again.", "duplicate_adjustment_number"),
        ["ux_warehouse_transfers_shop_number"] = ("This transfer number is already used. Try again.", "duplicate_transfer_number"),
        ["ux_warehouse_transfer_items_sku_once"] = ("List each SKU once.", "duplicate_transfer_line"),
    };

    private static readonly (string Prefix, string Message, string Code)[] RaisedErrors =
    [
        ("insufficient_stock", "There is not enough stock for this operation.", "insufficient_stock"),
        ("inventory_immutable", "Inventory history cannot be changed.", "inventory_immutable"),
    ];

    public async Task<IInventoryTransactionScope> BeginTransactionAsync(CancellationToken cancellationToken)
    {
        var current = db.Database.CurrentTransaction;
        if (current is null) return new Scope(await db.Database.BeginTransactionAsync(cancellationToken));
        var savepoint = "inventory_" + Guid.NewGuid().ToString("N");
        await current.CreateSavepointAsync(savepoint, cancellationToken);
        return new Scope(current, savepoint);
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg
            && pg.ConstraintName is not null && UniqueViolations.TryGetValue(pg.ConstraintName, out var message))
        {
            throw new BusinessRuleViolationException(message.Message, message.Code);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.RaiseException } pg
            && RaisedErrors.Any(x => pg.MessageText.StartsWith(x.Prefix, StringComparison.Ordinal)))
        {
            var error = RaisedErrors.First(x => pg.MessageText.StartsWith(x.Prefix, StringComparison.Ordinal));
            throw new BusinessRuleViolationException(error.Message, error.Code);
        }
    }

    public void Add<T>(T entity) where T : class => db.Set<T>().Add(entity);

    public Task<Shop?> GetShopWithSettingsAsync(Guid shopId, CancellationToken cancellationToken) =>
        db.Shops.Include(x => x.Setting).SingleOrDefaultAsync(x => x.ShopId == shopId, cancellationToken);

    public async Task LockShopSettingsAsync(Guid tenantId, Guid shopId, CancellationToken cancellationToken)
    {
        await using var command = Command(
            "SELECT shop_setting_id FROM shop_settings WHERE tenant_id = @tenantId AND shop_id = @shopId FOR UPDATE",
            ("tenantId", tenantId), ("shopId", shopId));
        await command.ExecuteScalarAsync(cancellationToken);
    }

    public Task<List<Warehouse>> GetWarehousesAsync(bool includeInactive, CancellationToken cancellationToken) =>
        db.Warehouses.Where(x => includeInactive || x.IsActive).OrderBy(x => x.WarehouseCode).ToListAsync(cancellationToken);

    public Task<Warehouse?> GetWarehouseAsync(Guid warehouseId, CancellationToken cancellationToken) =>
        db.Warehouses.SingleOrDefaultAsync(x => x.WarehouseId == warehouseId, cancellationToken);

    public Task<bool> WarehouseCodeExistsAsync(string code, Guid? exceptWarehouseId, CancellationToken cancellationToken) =>
        db.Warehouses.AnyAsync(x => x.WarehouseCode == code && x.WarehouseId != exceptWarehouseId, cancellationToken);

    public Task<bool> WarehouseHasStockAsync(Guid warehouseId, CancellationToken cancellationToken) =>
        db.InventoryStock.AnyAsync(x => x.WarehouseId == warehouseId
            && (x.OnHandQuantity != 0 || x.ReservedQuantity != 0 || x.DamagedQuantity != 0 || x.DefectiveQuantity != 0), cancellationToken);

    public async Task<Dictionary<Guid, SkuInfo>> GetSkusAsync(IReadOnlyCollection<Guid> skuIds, CancellationToken cancellationToken)
    {
        if (skuIds.Count == 0) return [];
        var rows = await SkuQuery(db.ProductSkus.AsNoTracking().Where(x => skuIds.Contains(x.ProductSkuId))).ToListAsync(cancellationToken);
        return rows.ToDictionary(x => x.ProductSkuId);
    }

    public async Task<Dictionary<StockKey, InventoryStock>> LockStockAsync(
        Guid tenantId, Guid shopId, IReadOnlyCollection<StockKey> keys, CancellationToken cancellationToken)
    {
        var ordered = keys.Distinct().OrderBy(x => x.ProductSkuId).ThenBy(x => x.WarehouseId).ToList();
        if (ordered.Count == 0) return [];
        var now = DateTimeOffset.UtcNow;
        foreach (var key in ordered)
        {
            await using var insert = Command("""
                INSERT INTO inventory_stock (inventory_stock_id, tenant_id, shop_id, product_sku_id, warehouse_id,
                    on_hand_quantity, reserved_quantity, damaged_quantity, defective_quantity, created_at, updated_at)
                VALUES (@id, @tenantId, @shopId, @skuId, @warehouseId, 0, 0, 0, 0, @now, @now)
                ON CONFLICT (tenant_id, shop_id, product_sku_id, warehouse_id) DO NOTHING
                """, ("id", Guid.CreateVersion7()), ("tenantId", tenantId), ("shopId", shopId),
                ("skuId", key.ProductSkuId), ("warehouseId", key.WarehouseId), ("now", now));
            await insert.ExecuteNonQueryAsync(cancellationToken);
        }

        // Lock in a fixed (sku, warehouse) order so concurrent multi-line operations cannot deadlock.
        var ids = new List<Guid>();
        foreach (var key in ordered)
        {
            await using var select = Command("""
                SELECT inventory_stock_id FROM inventory_stock
                WHERE tenant_id = @tenantId AND shop_id = @shopId AND product_sku_id = @skuId AND warehouse_id = @warehouseId
                FOR UPDATE
                """, ("tenantId", tenantId), ("shopId", shopId), ("skuId", key.ProductSkuId), ("warehouseId", key.WarehouseId));
            ids.Add((Guid)(await select.ExecuteScalarAsync(cancellationToken))!);
        }

        // Values read before the lock may be stale: refresh anything already tracked.
        foreach (var entry in db.ChangeTracker.Entries<InventoryStock>().Where(x => ids.Contains(x.Entity.InventoryStockId)).ToList())
            await entry.ReloadAsync(cancellationToken);
        var rows = await db.InventoryStock.Where(x => ids.Contains(x.InventoryStockId)).ToListAsync(cancellationToken);
        return rows.ToDictionary(x => new StockKey(x.ProductSkuId, x.WarehouseId));
    }

    public async Task<(List<StockRow> Items, int TotalCount)> SearchStockAsync(StockSearchCriteria criteria, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        var query = StockJoin();
        if (criteria.WarehouseId is Guid warehouseId) query = query.Where(x => x.Stock.WarehouseId == warehouseId);
        if (criteria.ProductSkuId is Guid skuId) query = query.Where(x => x.Stock.ProductSkuId == skuId);
        if (criteria.LowStockOnly)
            query = query.Where(x => x.Stock.MinimumQuantity != null
                && x.Stock.OnHandQuantity - x.Stock.ReservedQuantity <= x.Stock.MinimumQuantity);
        if (criteria.InStockOnly)
            query = query.Where(x => x.Stock.OnHandQuantity != 0 || x.Stock.ReservedQuantity != 0
                || x.Stock.DamagedQuantity != 0 || x.Stock.DefectiveQuantity != 0);
        if (!string.IsNullOrWhiteSpace(criteria.Search))
        {
            var term = "%" + EscapeLike(criteria.Search.Trim()) + "%";
            query = query.Where(x => EF.Functions.ILike(x.Sku.Product.ProductName, term) || EF.Functions.ILike(x.Sku.SkuCode, term));
        }
        var total = await query.CountAsync(cancellationToken);
        var items = await ToRows(query.OrderBy(x => x.Sku.Product.ProductName).ThenBy(x => x.Sku.SkuCode).ThenBy(x => x.Warehouse.WarehouseCode)
            .Skip((criteria.Page - 1) * criteria.PageSize).Take(criteria.PageSize)).ToListAsync(cancellationToken);
        return (items, total);
    }

    public Task<List<StockRow>> GetStockForSkuAsync(Guid productSkuId, CancellationToken cancellationToken) =>
        ToRows(StockJoin().Where(x => x.Stock.ProductSkuId == productSkuId).OrderBy(x => x.Warehouse.WarehouseCode)).ToListAsync(cancellationToken);

    public Task<int> CountLowStockAsync(CancellationToken cancellationToken) =>
        db.InventoryStock.CountAsync(x => x.MinimumQuantity != null
            && x.OnHandQuantity - x.ReservedQuantity <= x.MinimumQuantity, cancellationToken);

    public async Task<StockTotals> GetStockTotalsAsync(CancellationToken cancellationToken)
    {
        var rows = db.InventoryStock.AsNoTracking();
        var stocked = await rows.Where(x => x.OnHandQuantity != 0 || x.ReservedQuantity != 0 || x.DamagedQuantity != 0 || x.DefectiveQuantity != 0)
            .Select(x => x.ProductSkuId).Distinct().CountAsync(cancellationToken);
        var totals = await rows.GroupBy(_ => 1).Select(g => new
        {
            OnHand = g.Sum(x => x.OnHandQuantity),
            Reserved = g.Sum(x => x.ReservedQuantity),
            Damaged = g.Sum(x => x.DamagedQuantity),
            Defective = g.Sum(x => x.DefectiveQuantity),
        }).SingleOrDefaultAsync(cancellationToken);
        return new StockTotals(stocked, totals?.OnHand ?? 0, totals?.Reserved ?? 0, totals?.Damaged ?? 0, totals?.Defective ?? 0);
    }

    public async Task<(List<InventoryTransaction> Items, int TotalCount)> SearchTransactionsAsync(
        TransactionSearchCriteria criteria, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        var query = db.InventoryTransactions.AsNoTracking();
        if (criteria.WarehouseId is Guid warehouseId) query = query.Where(x => x.WarehouseId == warehouseId);
        if (criteria.ProductSkuId is Guid skuId) query = query.Where(x => x.ProductSkuId == skuId);
        if (!string.IsNullOrWhiteSpace(criteria.TransactionType)) query = query.Where(x => x.TransactionType == criteria.TransactionType);
        if (criteria.OrderId is Guid orderId) query = query.Where(x => x.OrderId == orderId);
        if (criteria.SalesReturnId is Guid returnId) query = query.Where(x => x.SalesReturnId == returnId);
        if (criteria.FromDate is DateOnly from) query = query.Where(x => x.TransactionDate >= from);
        if (criteria.ToDate is DateOnly to) query = query.Where(x => x.TransactionDate <= to);
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(x => x.SequenceNumber)
            .Skip((criteria.Page - 1) * criteria.PageSize).Take(criteria.PageSize).ToListAsync(cancellationToken);
        return (items, total);
    }

    public async Task LockOrderAsync(Guid tenantId, Guid shopId, Guid orderId, CancellationToken cancellationToken)
    {
        await using var command = Command(
            "SELECT order_id FROM orders WHERE tenant_id = @tenantId AND shop_id = @shopId AND order_id = @orderId FOR UPDATE",
            ("tenantId", tenantId), ("shopId", shopId), ("orderId", orderId));
        await command.ExecuteScalarAsync(cancellationToken);
    }

    public async Task<List<OrderLineLedger>> GetOrderLedgerAsync(Guid orderId, CancellationToken cancellationToken)
    {
        // Rows already added in this unit of work (not yet saved) count too.
        var pending = db.ChangeTracker.Entries<InventoryTransaction>()
            .Where(x => x.State == EntityState.Added && x.Entity.OrderId == orderId && x.Entity.OrderItemId != null)
            .Select(x => x.Entity).ToList();
        var saved = await db.InventoryTransactions.AsNoTracking()
            .Where(x => x.OrderId == orderId && x.OrderItemId != null)
            .GroupBy(x => new { x.OrderItemId, x.WarehouseId, x.StockBucket, x.OrderFulfillmentId })
            .Select(g => new OrderLineLedger(g.Key.OrderItemId!.Value, g.Key.WarehouseId, g.Key.StockBucket, g.Key.OrderFulfillmentId, g.Sum(x => x.Quantity)))
            .ToListAsync(cancellationToken);
        saved.AddRange(pending.Select(x => new OrderLineLedger(x.OrderItemId!.Value, x.WarehouseId, x.StockBucket, x.OrderFulfillmentId, x.Quantity)));
        return saved;
    }

    public Task<List<Vyapar.Domain.Entities.Orders.OrderFulfillment>> GetFulfillmentsAsync(Guid orderId, CancellationToken cancellationToken) =>
        db.OrderFulfillments.Include(x => x.Items).Where(x => x.OrderId == orderId).ToListAsync(cancellationToken);

    public Task<bool> HasReturnPostingsAsync(Guid salesReturnId, CancellationToken cancellationToken) =>
        db.InventoryTransactions.AnyAsync(x => x.SalesReturnId == salesReturnId, cancellationToken);

    public Task<List<ValuationEntry>> GetValuationEntriesAsync(Guid? warehouseId, DateOnly? asOf, CancellationToken cancellationToken)
    {
        var query = db.InventoryTransactions.AsNoTracking().Where(x => x.StockBucket == StockBuckets.OnHand);
        if (asOf is DateOnly date) query = query.Where(x => x.TransactionDate <= date);
        // Transfers move cost between warehouses, so a single-warehouse report still replays the whole SKU history.
        _ = warehouseId;
        return query.OrderBy(x => x.SequenceNumber)
            .Select(x => new ValuationEntry(x.SequenceNumber, x.ProductSkuId, x.WarehouseId, x.TransactionType, x.Quantity, x.UnitCost,
                x.MovementId, x.TransactionDate))
            .ToListAsync(cancellationToken);
    }

    public Task<InventoryAdjustment?> GetAdjustmentAsync(Guid adjustmentId, CancellationToken cancellationToken) =>
        db.InventoryAdjustments.SingleOrDefaultAsync(x => x.InventoryAdjustmentId == adjustmentId, cancellationToken);

    public Task LockAdjustmentAsync(Guid adjustmentId, CancellationToken cancellationToken) =>
        LockRowAsync("inventory_adjustments", "inventory_adjustment_id", adjustmentId, cancellationToken);

    public async Task<(List<InventoryAdjustment> Items, int TotalCount)> SearchAdjustmentsAsync(
        string? status, Guid? warehouseId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = db.InventoryAdjustments.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(x => x.Status == status);
        if (warehouseId is Guid id) query = query.Where(x => x.WarehouseId == id);
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(x => x.RequestedAt).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return (items, total);
    }

    public Task<WarehouseTransfer?> GetTransferAsync(Guid transferId, CancellationToken cancellationToken) =>
        db.WarehouseTransfers.Include(x => x.Items).SingleOrDefaultAsync(x => x.WarehouseTransferId == transferId, cancellationToken);

    public Task LockTransferAsync(Guid transferId, CancellationToken cancellationToken) =>
        LockRowAsync("warehouse_transfers", "warehouse_transfer_id", transferId, cancellationToken);

    public async Task<(List<WarehouseTransfer> Items, int TotalCount)> SearchTransfersAsync(
        string? status, Guid? warehouseId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = db.WarehouseTransfers.AsNoTracking().Include(x => x.Items).AsQueryable();
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(x => x.Status == status);
        if (warehouseId is Guid id) query = query.Where(x => x.SourceWarehouseId == id || x.DestinationWarehouseId == id);
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(x => x.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return (items, total);
    }

    public async Task<Dictionary<Guid, string>> GetUserNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        if (userIds.Count == 0) return [];
        var rows = await db.TenantUsers
            .Where(x => userIds.Contains(x.UserId))
            .Select(x => new { x.UserId, x.User.FullName, x.User.Email })
            .ToListAsync(cancellationToken);
        return rows.GroupBy(x => x.UserId).ToDictionary(x => x.Key, x => x.First().FullName ?? x.First().Email ?? "User");
    }

    private static IQueryable<SkuInfo> SkuQuery(IQueryable<ProductSku> skus) =>
        skus.Select(x => new SkuInfo(
            x.ProductSkuId, x.ProductId, x.Product.ProductName, x.SkuCode,
            x.Variant != null ? x.Variant.VariantName : null,
            x.PackagingOption.PackagingName, x.PackagingOption.SellingUnit.UnitName,
            x.IsActive && x.Product.IsActive));

    /// <summary>Stock joined to its SKU and warehouse; filter and sort on the entities, then project with <see cref="ToRows"/>.</summary>
    private IQueryable<StockJoinRow> StockJoin() =>
        from stock in db.InventoryStock.AsNoTracking()
        join sku in db.ProductSkus.AsNoTracking() on stock.ProductSkuId equals sku.ProductSkuId
        join warehouse in db.Warehouses.AsNoTracking() on stock.WarehouseId equals warehouse.WarehouseId
        select new StockJoinRow { Stock = stock, Sku = sku, Warehouse = warehouse };

    private static IQueryable<StockRow> ToRows(IQueryable<StockJoinRow> query) =>
        query.Select(x => new StockRow(
            x.Stock,
            new SkuInfo(
                x.Sku.ProductSkuId, x.Sku.ProductId, x.Sku.Product.ProductName, x.Sku.SkuCode,
                x.Sku.Variant != null ? x.Sku.Variant.VariantName : null,
                x.Sku.PackagingOption.PackagingName, x.Sku.PackagingOption.SellingUnit.UnitName,
                x.Sku.IsActive && x.Sku.Product.IsActive),
            x.Warehouse.WarehouseCode,
            x.Warehouse.WarehouseName));

    private sealed class StockJoinRow
    {
        public required InventoryStock Stock { get; init; }
        public required ProductSku Sku { get; init; }
        public required Warehouse Warehouse { get; init; }
    }

    private async Task LockRowAsync(string table, string column, Guid id, CancellationToken cancellationToken)
    {
        await using var command = Command($"SELECT {column} FROM {table} WHERE {column} = @id FOR UPDATE", ("id", id));
        await command.ExecuteScalarAsync(cancellationToken);
    }

    private DbCommand Command(string sql, params (string Name, object Value)[] parameters)
    {
        var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }
        return command;
    }

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);

    private sealed class Scope(IDbContextTransaction transaction, string? savepoint = null) : IInventoryTransactionScope
    {
        private bool completed;

        public async Task CommitAsync(CancellationToken cancellationToken)
        {
            if (savepoint is null) await transaction.CommitAsync(cancellationToken);
            else await transaction.ReleaseSavepointAsync(savepoint, cancellationToken);
            completed = true;
        }

        public async ValueTask DisposeAsync()
        {
            if (!completed)
            {
                if (savepoint is null) await transaction.RollbackAsync();
                else await transaction.RollbackToSavepointAsync(savepoint);
            }
            if (savepoint is null) await transaction.DisposeAsync();
        }
    }
}

/// <summary>
/// Claims outbox messages through SECURITY DEFINER functions (the worker has no tenant context). Claimed rows are
/// leased for five minutes, so a crashed worker's messages are retried.
/// </summary>
public sealed class OutboxStore(VyaparDbContext db) : IOutboxStore
{
    public async Task<IReadOnlyList<OutboxMessage>> ClaimAsync(int batchSize, string workerId, TimeSpan lease, int maxAttempts, CancellationToken cancellationToken) =>
        await db.OutboxMessages.FromSqlInterpolated($"SELECT * FROM outbox_claim({batchSize}, {workerId}, {(int)lease.TotalSeconds}, {maxAttempts})")
            .IgnoreQueryFilters().AsNoTracking().ToListAsync(cancellationToken);

    public async Task<bool> MarkProcessedAsync(Guid outboxMessageId, string workerId, int durationMs, CancellationToken cancellationToken) =>
        await db.Database.SqlQuery<bool>($"SELECT outbox_complete({outboxMessageId}, {workerId}, {durationMs}) AS \"Value\"").SingleAsync(cancellationToken);

    public async Task<string?> MarkFailedAsync(Guid outboxMessageId, string workerId, string failure, OutboxRetryPolicy policy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(policy);
        return await db.Database.SqlQuery<string?>(
            $"SELECT outbox_fail({outboxMessageId}, {workerId}, {failure}, {policy.MaxAttempts}, {policy.BaseDelaySeconds}, {policy.MaxDelaySeconds}) AS \"Value\"")
            .SingleAsync(cancellationToken);
    }
}
