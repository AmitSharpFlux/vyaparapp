using Vyapar.Domain.Entities.Inventory;
using Vyapar.Domain.Entities.Shops;

namespace Vyapar.Application.Inventory;

public interface IInventoryTransactionScope : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken);
}

public sealed record StockKey(Guid ProductSkuId, Guid WarehouseId);

public sealed record SkuInfo(Guid ProductSkuId, Guid ProductId, string ProductName, string SkuCode, string? VariantName, string PackagingName, string UnitName, bool IsActive);

public sealed record StockRow(InventoryStock Stock, SkuInfo Sku, string WarehouseCode, string WarehouseName);

public sealed record StockTotals(int StockedSkus, decimal OnHand, decimal Reserved, decimal Damaged, decimal Defective);

public sealed record StockSearchCriteria(
    Guid? WarehouseId, Guid? ProductSkuId, string? Search, bool LowStockOnly, bool InStockOnly, int Page, int PageSize);

public sealed record TransactionSearchCriteria(
    Guid? WarehouseId, Guid? ProductSkuId, string? TransactionType, Guid? OrderId, Guid? SalesReturnId,
    DateOnly? FromDate, DateOnly? ToDate, int Page, int PageSize);

/// <summary>Signed sums of an order line's ledger rows in one warehouse and bucket.</summary>
public sealed record OrderLineLedger(Guid OrderItemId, Guid WarehouseId, string StockBucket, Guid? OrderFulfillmentId, decimal Quantity);

/// <summary>An on-hand movement used to replay valuation.</summary>
public sealed record ValuationEntry(
    long SequenceNumber, Guid ProductSkuId, Guid WarehouseId, string TransactionType, decimal Quantity, decimal? UnitCost,
    Guid MovementId, DateOnly TransactionDate);

public interface IInventoryRepository
{
    Task<IInventoryTransactionScope> BeginTransactionAsync(CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
    void Add<T>(T entity) where T : class;

    Task<Shop?> GetShopWithSettingsAsync(Guid shopId, CancellationToken cancellationToken);

    /// <summary>Locks the shop's settings row so concurrent changes to inventory settings queue up.</summary>
    Task LockShopSettingsAsync(Guid tenantId, Guid shopId, CancellationToken cancellationToken);

    // Warehouses
    Task<List<Warehouse>> GetWarehousesAsync(bool includeInactive, CancellationToken cancellationToken);
    Task<Warehouse?> GetWarehouseAsync(Guid warehouseId, CancellationToken cancellationToken);
    Task<bool> WarehouseCodeExistsAsync(string code, Guid? exceptWarehouseId, CancellationToken cancellationToken);
    Task<bool> WarehouseHasStockAsync(Guid warehouseId, CancellationToken cancellationToken);

    // SKUs
    Task<Dictionary<Guid, SkuInfo>> GetSkusAsync(IReadOnlyCollection<Guid> skuIds, CancellationToken cancellationToken);

    // Stock
    /// <summary>Creates any missing stock rows and locks all of them (in a fixed order) until the transaction ends.</summary>
    Task<Dictionary<StockKey, InventoryStock>> LockStockAsync(
        Guid tenantId, Guid shopId, IReadOnlyCollection<StockKey> keys, CancellationToken cancellationToken);

    Task<(List<StockRow> Items, int TotalCount)> SearchStockAsync(StockSearchCriteria criteria, CancellationToken cancellationToken);
    Task<List<StockRow>> GetStockForSkuAsync(Guid productSkuId, CancellationToken cancellationToken);
    Task<int> CountLowStockAsync(CancellationToken cancellationToken);
    Task<StockTotals> GetStockTotalsAsync(CancellationToken cancellationToken);

    // Transactions
    Task<(List<InventoryTransaction> Items, int TotalCount)> SearchTransactionsAsync(
        TransactionSearchCriteria criteria, CancellationToken cancellationToken);
    Task LockOrderAsync(Guid tenantId, Guid shopId, Guid orderId, CancellationToken cancellationToken);
    Task<List<OrderLineLedger>> GetOrderLedgerAsync(Guid orderId, CancellationToken cancellationToken);
    /// <summary>The order's fulfillments with their lines (tracked, so in-memory changes are kept).</summary>
    Task<List<Vyapar.Domain.Entities.Orders.OrderFulfillment>> GetFulfillmentsAsync(Guid orderId, CancellationToken cancellationToken);
    Task<bool> HasReturnPostingsAsync(Guid salesReturnId, CancellationToken cancellationToken);
    Task<List<ValuationEntry>> GetValuationEntriesAsync(Guid? warehouseId, DateOnly? asOf, CancellationToken cancellationToken);

    // Adjustments and transfers
    Task<InventoryAdjustment?> GetAdjustmentAsync(Guid adjustmentId, CancellationToken cancellationToken);
    Task LockAdjustmentAsync(Guid adjustmentId, CancellationToken cancellationToken);
    Task<(List<InventoryAdjustment> Items, int TotalCount)> SearchAdjustmentsAsync(
        string? status, Guid? warehouseId, int page, int pageSize, CancellationToken cancellationToken);

    Task<WarehouseTransfer?> GetTransferAsync(Guid transferId, CancellationToken cancellationToken);
    Task LockTransferAsync(Guid transferId, CancellationToken cancellationToken);
    Task<(List<WarehouseTransfer> Items, int TotalCount)> SearchTransfersAsync(
        string? status, Guid? warehouseId, int page, int pageSize, CancellationToken cancellationToken);

    Task<Dictionary<Guid, string>> GetUserNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
}

/// <summary>How often and how fast a failing outbox message is retried before it is dead-lettered.</summary>
public sealed record OutboxRetryPolicy(int MaxAttempts, int BaseDelaySeconds, int MaxDelaySeconds);

/// <summary>
/// Claims and completes outbox messages for the background worker, across tenants. A claim is a lease: a message
/// whose worker stops before completing it is claimed again once the lease runs out.
/// </summary>
public interface IOutboxStore
{
    Task<IReadOnlyList<OutboxMessage>> ClaimAsync(int batchSize, string workerId, TimeSpan lease, int maxAttempts, CancellationToken cancellationToken);

    /// <summary>False when the lease was lost (another worker now owns the message).</summary>
    Task<bool> MarkProcessedAsync(Guid outboxMessageId, string workerId, int durationMs, CancellationToken cancellationToken);

    /// <summary>Returns the new status: <c>failed</c> (retry later) or <c>dead_letter</c>; null when the lease was lost.</summary>
    Task<string?> MarkFailedAsync(Guid outboxMessageId, string workerId, string failure, OutboxRetryPolicy policy, CancellationToken cancellationToken);
}

/// <summary>Wakes the worker when new outbox messages are committed. Best effort: the worker also polls.</summary>
public interface IOutboxSignal
{
    Task NotifyAsync(CancellationToken cancellationToken);
}

/// <summary>Handles one type of outbox event (for example by sending a notification). Must be idempotent.</summary>
public interface IOutboxMessageHandler
{
    string EventType { get; }
    Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken);
}
