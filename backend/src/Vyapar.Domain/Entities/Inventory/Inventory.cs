using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Inventory;

public static class StockValuationMethods
{
    public const string Fifo = "fifo";
    public const string WeightedAverage = "weighted_average";
    public static bool IsKnown(string value) => value is Fifo or WeightedAverage;
}

/// <summary>The quantity columns of a stock row. Every transaction changes exactly one bucket.</summary>
public static class StockBuckets
{
    /// <summary>Good, sellable stock physically present (includes reserved units).</summary>
    public const string OnHand = "on_hand";
    public const string Reserved = "reserved";
    public const string Damaged = "damaged";
    public const string Defective = "defective";
    public static bool IsKnown(string value) => value is OnHand or Reserved or Damaged or Defective;
}

public static class InventoryTransactionTypes
{
    public const string OpeningStock = "opening_stock";
    public const string StockIn = "stock_in";
    public const string SalesOut = "sales_out";
    public const string CustomerReturn = "customer_return";
    public const string SupplierReturn = "supplier_return";
    public const string StockAdjustment = "stock_adjustment";
    public const string WarehouseTransfer = "warehouse_transfer";
    public const string Damage = "damage";
    public const string Correction = "correction";
    public const string Reservation = "reservation";
    public const string ReservationRelease = "reservation_release";

    public static readonly IReadOnlyList<string> All =
    [
        OpeningStock, StockIn, SalesOut, CustomerReturn, SupplierReturn, StockAdjustment, WarehouseTransfer, Damage,
        Correction, Reservation, ReservationRelease,
    ];
}

public sealed class Warehouse : ITenantOwnedEntity
{
    public Guid WarehouseId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public required string WarehouseCode { get; set; }
    public required string WarehouseName { get; set; }
    public string? AddressLine1 { get; set; }
    public string? AddressLine2 { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    public string? PostalCode { get; set; }
    public string? ContactName { get; set; }
    public string? ContactPhone { get; set; }
    public string? ContactEmail { get; set; }
    public bool IsActive { get; set; } = true;
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// Current stock of one SKU in one warehouse. The quantities are a cache of the transaction ledger: a deferred
/// database trigger checks at commit that each bucket equals the sum of its transactions.
/// </summary>
public sealed class InventoryStock : ITenantOwnedEntity
{
    public Guid InventoryStockId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid ProductSkuId { get; set; }
    public Guid WarehouseId { get; set; }
    public decimal OnHandQuantity { get; set; }
    public decimal ReservedQuantity { get; set; }
    public decimal DamagedQuantity { get; set; }
    public decimal DefectiveQuantity { get; set; }

    /// <summary>Low-stock threshold: the row is low when available quantity is at or below it.</summary>
    public decimal? MinimumQuantity { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public decimal AvailableQuantity => OnHandQuantity - ReservedQuantity;
    public decimal TotalQuantity => OnHandQuantity + DamagedQuantity + DefectiveQuantity;

    public decimal Get(string bucket) => bucket switch
    {
        StockBuckets.OnHand => OnHandQuantity,
        StockBuckets.Reserved => ReservedQuantity,
        StockBuckets.Damaged => DamagedQuantity,
        StockBuckets.Defective => DefectiveQuantity,
        _ => throw new ArgumentOutOfRangeException(nameof(bucket), bucket, "Unknown stock bucket."),
    };

    public void Set(string bucket, decimal value)
    {
        switch (bucket)
        {
            case StockBuckets.OnHand: OnHandQuantity = value; break;
            case StockBuckets.Reserved: ReservedQuantity = value; break;
            case StockBuckets.Damaged: DamagedQuantity = value; break;
            case StockBuckets.Defective: DefectiveQuantity = value; break;
            default: throw new ArgumentOutOfRangeException(nameof(bucket), bucket, "Unknown stock bucket.");
        }
    }
}

/// <summary>One append-only stock movement of one bucket. Never updated or deleted.</summary>
public sealed class InventoryTransaction : ITenantOwnedEntity
{
    public Guid InventoryTransactionId { get; set; } = Guid.CreateVersion7();

    /// <summary>Database identity giving the exact posting order (used for valuation replay).</summary>
    public long SequenceNumber { get; set; }

    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid InventoryStockId { get; set; }
    public Guid ProductSkuId { get; set; }
    public Guid WarehouseId { get; set; }
    public required string TransactionType { get; set; }
    public required string StockBucket { get; set; }

    /// <summary>Signed change of the bucket.</summary>
    public decimal Quantity { get; set; }
    public decimal PreviousQuantity { get; set; }
    public decimal UpdatedQuantity { get; set; }

    /// <summary>Cost per unit for stock received (opening, stock-in, cost-bearing adjustments); a snapshot that never changes.</summary>
    public decimal? UnitCost { get; set; }

    /// <summary>Groups the rows of one posting (for example both sides of a transfer).</summary>
    public Guid MovementId { get; set; }

    public string? ReferenceType { get; set; }
    public Guid? ReferenceId { get; set; }
    public string? ReferenceNumber { get; set; }
    public Guid? OrderId { get; set; }
    public Guid? OrderItemId { get; set; }
    public Guid? OrderFulfillmentId { get; set; }
    public Guid? SalesReturnId { get; set; }
    public Guid? WarehouseTransferId { get; set; }
    public Guid? InventoryAdjustmentId { get; set; }
    public DateOnly TransactionDate { get; set; }
    public string? Remarks { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public static class InventoryAdjustmentTypes
{
    /// <summary>Set the bucket to a counted quantity.</summary>
    public const string PhysicalCount = "physical_count";
    public const string Increase = "increase";
    public const string Decrease = "decrease";

    /// <summary>Move good stock to the damaged bucket.</summary>
    public const string MarkDamaged = "mark_damaged";

    /// <summary>Move good stock to the defective bucket.</summary>
    public const string MarkDefective = "mark_defective";

    /// <summary>Send stock back to a supplier (reduces the chosen bucket).</summary>
    public const string SupplierReturn = "supplier_return";

    public static bool IsKnown(string value) =>
        value is PhysicalCount or Increase or Decrease or MarkDamaged or MarkDefective or SupplierReturn;
}

public static class InventoryAdjustmentStatuses
{
    public const string PendingApproval = "pending_approval";
    public const string Applied = "applied";
    public const string Rejected = "rejected";
    public const string Cancelled = "cancelled";
}

public sealed class InventoryAdjustment : ITenantOwnedEntity
{
    public Guid InventoryAdjustmentId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public required string AdjustmentNumber { get; set; }
    public Guid WarehouseId { get; set; }
    public Guid ProductSkuId { get; set; }
    public required string AdjustmentType { get; set; }
    public required string StockBucket { get; set; }

    /// <summary>Requested change for increase/decrease/move types (always positive).</summary>
    public decimal? Quantity { get; set; }

    /// <summary>Counted quantity for a physical count.</summary>
    public decimal? CountedQuantity { get; set; }

    /// <summary>The bucket's quantity when the adjustment was requested.</summary>
    public decimal SystemQuantity { get; set; }

    /// <summary>Signed change actually posted to the bucket (set when applied).</summary>
    public decimal? AppliedQuantityChange { get; set; }

    public decimal? UnitCost { get; set; }
    public required string Reason { get; set; }
    public string? Remarks { get; set; }
    public string Status { get; set; } = InventoryAdjustmentStatuses.PendingApproval;
    public bool RequiresApproval { get; set; }
    public Guid RequestedByUserId { get; set; }
    public DateTimeOffset RequestedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? DecidedByUserId { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecisionRemarks { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public static class WarehouseTransferStatuses
{
    public const string Pending = "pending";
    public const string Completed = "completed";
    public const string Cancelled = "cancelled";
}

public sealed class WarehouseTransfer : ITenantOwnedEntity
{
    public Guid WarehouseTransferId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public required string TransferNumber { get; set; }
    public Guid SourceWarehouseId { get; set; }
    public Guid DestinationWarehouseId { get; set; }
    public DateOnly TransferDate { get; set; }
    public string Status { get; set; } = WarehouseTransferStatuses.Pending;
    public string? Notes { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? CompletedByUserId { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public Guid? CancelledByUserId { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public string? CancellationReason { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public ICollection<WarehouseTransferItem> Items { get; } = [];
}

public sealed class WarehouseTransferItem : ITenantOwnedEntity
{
    public Guid WarehouseTransferItemId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid WarehouseTransferId { get; set; }
    public Guid ProductSkuId { get; set; }
    public decimal Quantity { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// Transactional outbox: events written in the same transaction as the business change and dispatched later by
/// the background worker (notifications are never sent from business logic).
/// </summary>
public sealed class OutboxMessage : ITenantOwnedEntity
{
    public Guid OutboxMessageId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid? ShopId { get; set; }
    public required string EventType { get; set; }
    public required string Payload { get; set; }
    public DateTimeOffset OccurredAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ProcessedAt { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset? NextAttemptAt { get; set; }
    public string? LastError { get; set; }

    /// <summary>pending → processing → processed; failed (retrying with back-off) or dead_letter after the attempt limit.</summary>
    public string Status { get; set; } = OutboxMessageStatuses.Pending;

    /// <summary>While processing: the claiming worker and its lease. An expired lease (worker died) is claimed again.</summary>
    public string? LockedBy { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
    public DateTimeOffset? LastAttemptAt { get; set; }
    public DateTimeOffset? DeadLetteredAt { get; set; }
    public int? DurationMs { get; set; }

    /// <summary>Optional; unique per tenant, so a producer can never enqueue the same event twice.</summary>
    public string? IdempotencyKey { get; set; }
}

public static class OutboxMessageStatuses
{
    public const string Pending = "pending";
    public const string Processing = "processing";
    public const string Processed = "processed";
    public const string Failed = "failed";
    public const string DeadLetter = "dead_letter";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Pending, Processing, Processed, Failed, DeadLetter };
}

public static class OutboxEventTypes
{
    public const string LowStock = "inventory.low_stock";
    public const string OrderStatusChanged = "orders.status_changed";
    public const string FulfillmentUpdated = "orders.fulfillment_updated";
    public const string ReturnDecided = "returns.status_changed";
    public const string PaymentRecorded = "payments.recorded";
    public const string Announcement = "notifications.announcement";
}
