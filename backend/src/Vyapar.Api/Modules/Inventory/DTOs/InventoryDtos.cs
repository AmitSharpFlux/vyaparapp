using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Inventory.DTOs;

// ---------- Requests ----------

public sealed class InventorySettingsRequest
{
    public bool InventoryEnabled { get; init; }
    public bool AllowNegativeStock { get; init; }
    public bool LowStockAlertsEnabled { get; init; } = true;
    public bool ReserveStockOnConfirmation { get; init; } = true;
    public bool RequireAdjustmentApproval { get; init; } = true;

    /// <summary><c>fifo</c> or <c>weighted_average</c>.</summary>
    [Required, RegularExpression("^(fifo|weighted_average)$")] public string StockValuationMethod { get; init; } = "weighted_average";

    /// <summary>Warehouse used by orders and returns. When inventory is enabled without one, a MAIN warehouse is created.</summary>
    public Guid? DefaultWarehouseId { get; init; }
}

public sealed class WarehouseRequest
{
    [Required, MaxLength(20), RegularExpression("^[A-Za-z0-9_-]+$")] public string WarehouseCode { get; init; } = string.Empty;
    [Required, MaxLength(150)] public string WarehouseName { get; init; } = string.Empty;
    [MaxLength(250)] public string? AddressLine1 { get; init; }
    [MaxLength(250)] public string? AddressLine2 { get; init; }
    [MaxLength(100)] public string? City { get; init; }
    [MaxLength(100)] public string? State { get; init; }
    [MaxLength(10)] public string? PostalCode { get; init; }
    [MaxLength(150)] public string? ContactName { get; init; }
    [MaxLength(20)] public string? ContactPhone { get; init; }
    [MaxLength(255), EmailAddress] public string? ContactEmail { get; init; }
}

public sealed class StockInItemRequest
{
    [Required] public Guid ProductSkuId { get; init; }
    [Range(typeof(decimal), "0.0001", "999999999999")] public decimal Quantity { get; init; }

    /// <summary>Purchase cost per unit, kept as the valuation snapshot.</summary>
    [Range(typeof(decimal), "0", "999999999999")] public decimal UnitCost { get; init; }
}

public sealed class StockInRequest
{
    [Required] public Guid WarehouseId { get; init; }

    /// <summary><c>stock_in</c> (default) or <c>opening_stock</c>.</summary>
    [RegularExpression("^(stock_in|opening_stock)$")] public string? TransactionType { get; init; }

    public DateOnly? TransactionDate { get; init; }

    /// <summary>Supplier bill or delivery note number.</summary>
    [MaxLength(100)] public string? ReferenceNumber { get; init; }

    [MaxLength(1000)] public string? Remarks { get; init; }
    [Required, MinLength(1), MaxLength(200)] public IReadOnlyList<StockInItemRequest> Items { get; init; } = [];
}

public sealed class StockAdjustmentRequest
{
    [Required] public Guid WarehouseId { get; init; }
    [Required] public Guid ProductSkuId { get; init; }

    /// <summary>physical_count, increase, decrease, mark_damaged, mark_defective or supplier_return.</summary>
    [Required, MaxLength(20)] public string AdjustmentType { get; init; } = string.Empty;

    /// <summary>on_hand (default), damaged or defective.</summary>
    [RegularExpression("^(on_hand|damaged|defective)$")] public string? StockBucket { get; init; }

    public decimal? Quantity { get; init; }
    public decimal? CountedQuantity { get; init; }
    [Range(typeof(decimal), "0", "999999999999")] public decimal? UnitCost { get; init; }
    [Required, MaxLength(200)] public string Reason { get; init; } = string.Empty;
    [MaxLength(1000)] public string? Remarks { get; init; }
}

public sealed class InventoryDecisionRequest
{
    [MaxLength(1000)] public string? Remarks { get; init; }
}

public sealed class TransferItemRequest
{
    [Required] public Guid ProductSkuId { get; init; }
    [Range(typeof(decimal), "0.0001", "999999999999")] public decimal Quantity { get; init; }
}

public sealed class WarehouseTransferRequest
{
    [Required] public Guid SourceWarehouseId { get; init; }
    [Required] public Guid DestinationWarehouseId { get; init; }
    public DateOnly? TransferDate { get; init; }
    [MaxLength(1000)] public string? Notes { get; init; }
    [Required, MinLength(1), MaxLength(200)] public IReadOnlyList<TransferItemRequest> Items { get; init; } = [];

    /// <summary>Move the stock immediately (default) instead of leaving the transfer pending.</summary>
    public bool CompleteNow { get; init; } = true;
}

public sealed class CancelTransferRequest
{
    [Required, MaxLength(500)] public string Reason { get; init; } = string.Empty;
}

public sealed class ThresholdItemRequest
{
    [Required] public Guid ProductSkuId { get; init; }
    [Required] public Guid WarehouseId { get; init; }

    /// <summary>Low-stock level; null removes the threshold.</summary>
    [Range(typeof(decimal), "0", "999999999999")] public decimal? MinimumQuantity { get; init; }
}

public sealed class ThresholdsRequest
{
    [Required, MinLength(1), MaxLength(500)] public IReadOnlyList<ThresholdItemRequest> Items { get; init; } = [];
}

public sealed class StockListRequest
{
    public Guid? WarehouseId { get; init; }
    public Guid? ProductSkuId { get; init; }
    [MaxLength(100)] public string? Search { get; init; }
    public bool LowStockOnly { get; init; }
    public bool InStockOnly { get; init; }
    [Range(1, 100000)] public int Page { get; init; } = 1;
    [Range(1, 200)] public int PageSize { get; init; } = 50;
}

public sealed class TransactionListRequest
{
    public Guid? WarehouseId { get; init; }
    public Guid? ProductSkuId { get; init; }
    [MaxLength(30)] public string? TransactionType { get; init; }
    public Guid? OrderId { get; init; }
    public Guid? SalesReturnId { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    [Range(1, 100000)] public int Page { get; init; } = 1;
    [Range(1, 200)] public int PageSize { get; init; } = 50;
}

public sealed class InventoryDocumentListRequest
{
    [MaxLength(20)] public string? Status { get; init; }
    public Guid? WarehouseId { get; init; }
    [Range(1, 100000)] public int Page { get; init; } = 1;
    [Range(1, 200)] public int PageSize { get; init; } = 25;
}

public sealed class ValuationRequest
{
    public Guid? WarehouseId { get; init; }
    public DateOnly? AsOf { get; init; }
}

// ---------- Responses ----------

public sealed record InventorySettingsResponse(
    bool InventoryEnabled,
    bool AllowNegativeStock,
    bool LowStockAlertsEnabled,
    bool ReserveStockOnConfirmation,
    bool RequireAdjustmentApproval,
    string StockValuationMethod,
    Guid? DefaultWarehouseId,
    string? DefaultWarehouseName);

public sealed record WarehouseResponse(
    Guid WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    string? AddressLine1,
    string? AddressLine2,
    string? City,
    string? State,
    string? PostalCode,
    string? ContactName,
    string? ContactPhone,
    string? ContactEmail,
    bool IsActive,
    bool IsDefault,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record StockResponse(
    Guid InventoryStockId,
    Guid ProductSkuId,
    Guid ProductId,
    string ProductName,
    string SkuCode,
    string? VariantName,
    string PackagingName,
    string UnitName,
    Guid WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    decimal OnHandQuantity,
    decimal ReservedQuantity,
    decimal AvailableQuantity,
    decimal DamagedQuantity,
    decimal DefectiveQuantity,
    decimal TotalQuantity,
    decimal? MinimumQuantity,
    bool IsLowStock,
    DateTimeOffset UpdatedAt);

public sealed record SkuStockResponse(
    Guid ProductSkuId,
    string ProductName,
    string SkuCode,
    string UnitName,
    decimal OnHandQuantity,
    decimal ReservedQuantity,
    decimal AvailableQuantity,
    decimal DamagedQuantity,
    decimal DefectiveQuantity,
    decimal TotalQuantity,
    IReadOnlyList<StockResponse> Warehouses);

public sealed record InventoryTransactionResponse(
    Guid InventoryTransactionId,
    long SequenceNumber,
    Guid ProductSkuId,
    string? ProductName,
    string? SkuCode,
    Guid WarehouseId,
    string? WarehouseName,
    string TransactionType,
    string StockBucket,
    decimal Quantity,
    decimal PreviousQuantity,
    decimal UpdatedQuantity,
    decimal? UnitCost,
    string? ReferenceType,
    Guid? ReferenceId,
    string? ReferenceNumber,
    Guid? OrderId,
    Guid? SalesReturnId,
    Guid? WarehouseTransferId,
    Guid? InventoryAdjustmentId,
    DateOnly TransactionDate,
    string? Remarks,
    Guid CreatedByUserId,
    string? CreatedByName,
    DateTimeOffset CreatedAt);

public sealed record StockInResponse(Guid ReferenceId, string? ReferenceNumber, IReadOnlyList<InventoryTransactionResponse> Transactions);

public sealed record StockAdjustmentResponse(
    Guid InventoryAdjustmentId,
    string AdjustmentNumber,
    Guid WarehouseId,
    string? WarehouseName,
    Guid ProductSkuId,
    string? ProductName,
    string? SkuCode,
    string AdjustmentType,
    string StockBucket,
    decimal? Quantity,
    decimal? CountedQuantity,
    decimal SystemQuantity,
    decimal? AppliedQuantityChange,
    decimal? UnitCost,
    string Reason,
    string? Remarks,
    string Status,
    bool RequiresApproval,
    Guid RequestedByUserId,
    string? RequestedByName,
    DateTimeOffset RequestedAt,
    Guid? DecidedByUserId,
    string? DecidedByName,
    DateTimeOffset? DecidedAt,
    string? DecisionRemarks);

public sealed record TransferItemResponse(Guid WarehouseTransferItemId, Guid ProductSkuId, string? ProductName, string? SkuCode, string? UnitName, decimal Quantity);

public sealed record WarehouseTransferResponse(
    Guid WarehouseTransferId,
    string TransferNumber,
    Guid SourceWarehouseId,
    string? SourceWarehouseName,
    Guid DestinationWarehouseId,
    string? DestinationWarehouseName,
    DateOnly TransferDate,
    string Status,
    string? Notes,
    Guid CreatedByUserId,
    string? CreatedByName,
    DateTimeOffset CreatedAt,
    Guid? CompletedByUserId,
    string? CompletedByName,
    DateTimeOffset? CompletedAt,
    Guid? CancelledByUserId,
    string? CancelledByName,
    DateTimeOffset? CancelledAt,
    string? CancellationReason,
    IReadOnlyList<TransferItemResponse> Items);

public sealed record ValuationRowResponse(
    Guid ProductSkuId,
    string? ProductName,
    string? SkuCode,
    Guid WarehouseId,
    string? WarehouseName,
    decimal Quantity,
    decimal FifoValue,
    decimal WeightedAverageValue,
    decimal Value,
    decimal UnitCost);

public sealed record ValuationResponse(
    string Method,
    DateOnly AsOf,
    Guid? WarehouseId,
    decimal TotalQuantity,
    decimal TotalValue,
    decimal TotalFifoValue,
    decimal TotalWeightedAverageValue,
    IReadOnlyList<ValuationRowResponse> Rows);

public sealed record InventoryDashboardResponse(
    bool InventoryEnabled,
    int ActiveWarehouses,
    int StockedSkus,
    decimal OnHandQuantity,
    decimal ReservedQuantity,
    decimal DamagedQuantity,
    decimal DefectiveQuantity,
    int LowStockCount,
    int PendingAdjustments,
    int PendingTransfers,
    IReadOnlyList<StockResponse> LowStockItems,
    IReadOnlyList<InventoryTransactionResponse> RecentTransactions);
