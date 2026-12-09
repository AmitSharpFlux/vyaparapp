using System.Globalization;
using System.Text.Json;
using Vyapar.Api.Modules.Pricing;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Application.Inventory;
using Vyapar.Domain.Entities.Inventory;
using Vyapar.Domain.Entities.Shops;

namespace Vyapar.Api.Modules.Inventory;

/// <summary>Current tenant, shop, user, clock and the shop's inventory settings.</summary>
public sealed class InventoryContext(IInventoryRepository inventory, ITenantContext tenant, TimeProvider clock)
{
    public const string MainWarehouseCode = "MAIN";

    public Guid TenantId => tenant.CurrentTenantId ?? throw new PermissionDeniedException("Select a business before performing this action.");
    public Guid ShopId => tenant.CurrentShopId ?? throw new PermissionDeniedException("Select a shop before performing this action.");
    public Guid UserId => tenant.CurrentUserId ?? throw new PermissionDeniedException("Sign in to perform this action.");
    public DateTimeOffset Now => clock.GetUtcNow();

    public async Task<Shop> ShopAsync(CancellationToken ct) =>
        await inventory.GetShopWithSettingsAsync(ShopId, ct) ?? throw new ResourceNotFoundException("Shop not found.");

    public async Task<ShopSetting> SettingsAsync(CancellationToken ct) =>
        (await ShopAsync(ct)).Setting ?? throw new BusinessRuleViolationException("Configure the shop settings first.", "shop_settings_missing");

    /// <summary>Settings of a shop that tracks inventory; operations that move stock are refused otherwise.</summary>
    public async Task<ShopSetting> RequireEnabledAsync(CancellationToken ct)
    {
        var settings = await SettingsAsync(ct);
        if (!settings.InventoryEnabled)
            throw new BusinessRuleViolationException("Inventory management is not enabled for this shop.", "inventory_disabled");
        return settings;
    }

    /// <summary>
    /// The warehouse used by orders and returns. A shop that tracks inventory always has one: if none is set, the
    /// first active warehouse is used, or a MAIN warehouse is created (saved with the caller's changes).
    /// </summary>
    public async Task<Guid> DefaultWarehouseAsync(ShopSetting settings, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.DefaultWarehouseId is Guid id) return id;
        var all = await inventory.GetWarehousesAsync(true, ct);
        var warehouse = all.FirstOrDefault(x => x.IsActive) ?? all.FirstOrDefault(x => x.WarehouseCode == MainWarehouseCode);
        if (warehouse is null)
        {
            warehouse = new Warehouse
            {
                TenantId = TenantId,
                ShopId = ShopId,
                WarehouseCode = MainWarehouseCode,
                WarehouseName = "Main warehouse",
                CreatedByUserId = UserId,
                CreatedAt = Now,
                UpdatedAt = Now,
            };
            inventory.Add(warehouse);
        }
        warehouse.IsActive = true;
        settings.DefaultWarehouseId = warehouse.WarehouseId;
        settings.UpdatedAt = Now;
        return warehouse.WarehouseId;
    }

    public DateOnly Today(ShopSetting settings) => PricingContext.Today(settings.TimeZone, Now);

    public static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static bool ValidQuantity(decimal quantity) => quantity > 0 && decimal.Round(quantity, 4) == quantity;
}

/// <summary>One signed change of one stock bucket.</summary>
public sealed record StockMovement(
    Guid ProductSkuId,
    Guid WarehouseId,
    string Bucket,
    decimal Quantity,
    string TransactionType,
    decimal? UnitCost = null,
    Guid? OrderItemId = null,
    Guid? OrderFulfillmentId = null,
    string? Remarks = null);

/// <summary>What a posting belongs to; copied onto every transaction row it creates.</summary>
public sealed record PostingReference(
    string ReferenceType,
    Guid? ReferenceId = null,
    string? ReferenceNumber = null,
    Guid? OrderId = null,
    Guid? SalesReturnId = null,
    Guid? WarehouseTransferId = null,
    Guid? InventoryAdjustmentId = null,
    DateOnly? TransactionDate = null,
    string? Remarks = null);

/// <summary>
/// The only way stock changes. Inside the caller's transaction it locks the affected stock rows (fixed order, so
/// concurrent postings queue instead of deadlocking), applies the movements, refuses negative or oversold stock
/// unless the shop allows negative stock, appends one transaction row per movement with previous and updated
/// quantities, and writes a low-stock outbox event when a row crosses its threshold. Changes are saved by the caller.
/// The database re-checks at commit that every stock row equals the sum of its transactions.
/// </summary>
public sealed class InventoryLedger(IInventoryRepository inventory, InventoryContext context)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<InventoryTransaction>> PostAsync(
        IReadOnlyList<StockMovement> movements, PostingReference reference, ShopSetting settings, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(movements);
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(settings);
        var effective = movements.Where(x => x.Quantity != 0).ToList();
        if (effective.Count == 0) return [];
        foreach (var movement in effective)
        {
            if (!StockBuckets.IsKnown(movement.Bucket)) throw new InvalidOperationException($"Unknown stock bucket '{movement.Bucket}'.");
            if (decimal.Round(movement.Quantity, 4) != movement.Quantity)
                throw new RequestValidationException("quantity", "Quantities can have at most 4 decimal places.");
        }

        var keys = effective.Select(x => new StockKey(x.ProductSkuId, x.WarehouseId)).Distinct().ToList();
        var rows = await inventory.LockStockAsync(context.TenantId, context.ShopId, keys, ct);
        var before = rows.ToDictionary(x => x.Key, x => (OnHand: x.Value.OnHandQuantity, Available: x.Value.AvailableQuantity));
        var movementId = Guid.CreateVersion7();
        var date = reference.TransactionDate ?? context.Today(settings);
        var now = context.Now;
        var posted = new List<InventoryTransaction>();

        foreach (var movement in effective)
        {
            var stock = rows[new StockKey(movement.ProductSkuId, movement.WarehouseId)];
            var previous = stock.Get(movement.Bucket);
            var updated = previous + movement.Quantity;
            stock.Set(movement.Bucket, updated);
            stock.UpdatedAt = now;
            var row = new InventoryTransaction
            {
                TenantId = context.TenantId,
                ShopId = context.ShopId,
                InventoryStockId = stock.InventoryStockId,
                ProductSkuId = movement.ProductSkuId,
                WarehouseId = movement.WarehouseId,
                TransactionType = movement.TransactionType,
                StockBucket = movement.Bucket,
                Quantity = movement.Quantity,
                PreviousQuantity = previous,
                UpdatedQuantity = updated,
                UnitCost = movement.UnitCost,
                MovementId = movementId,
                ReferenceType = reference.ReferenceType,
                ReferenceId = reference.ReferenceId,
                ReferenceNumber = reference.ReferenceNumber,
                OrderId = reference.OrderId,
                OrderItemId = movement.OrderItemId,
                OrderFulfillmentId = movement.OrderFulfillmentId,
                SalesReturnId = reference.SalesReturnId,
                WarehouseTransferId = reference.WarehouseTransferId,
                InventoryAdjustmentId = reference.InventoryAdjustmentId,
                TransactionDate = date,
                Remarks = movement.Remarks ?? reference.Remarks,
                CreatedByUserId = context.UserId,
                CreatedAt = now,
            };
            inventory.Add(row);
            posted.Add(row);
        }

        foreach (var (key, stock) in rows)
        {
            var (onHandBefore, availableBefore) = before[key];
            if (stock.ReservedQuantity < 0 || stock.DamagedQuantity < 0 || stock.DefectiveQuantity < 0)
                throw await ShortageAsync(key, stock, "There is not enough reserved, damaged or defective stock for this operation.", ct);
            var oversold = stock.OnHandQuantity < 0 && stock.OnHandQuantity < onHandBefore
                || stock.AvailableQuantity < 0 && stock.AvailableQuantity < availableBefore;
            if (oversold && !settings.AllowNegativeStock)
                throw await ShortageAsync(key, stock, null, ct);
            if (settings.LowStockAlertsEnabled && stock.MinimumQuantity is decimal minimum
                && availableBefore > minimum && stock.AvailableQuantity <= minimum)
                inventory.Add(LowStockEvent(stock, minimum, now));
        }
        return posted;
    }

    private OutboxMessage LowStockEvent(InventoryStock stock, decimal minimum, DateTimeOffset now) => new()
    {
        TenantId = context.TenantId,
        ShopId = context.ShopId,
        EventType = OutboxEventTypes.LowStock,
        OccurredAt = now,
        Payload = JsonSerializer.Serialize(new
        {
            stock.InventoryStockId,
            stock.ProductSkuId,
            stock.WarehouseId,
            AvailableQuantity = stock.AvailableQuantity,
            MinimumQuantity = minimum,
        }, JsonOptions),
    };

    private async Task<BusinessRuleViolationException> ShortageAsync(StockKey key, InventoryStock stock, string? message, CancellationToken ct)
    {
        var skus = await inventory.GetSkusAsync([key.ProductSkuId], ct);
        var warehouse = await inventory.GetWarehouseAsync(key.WarehouseId, ct);
        var sku = skus.TryGetValue(key.ProductSkuId, out var info) ? info.SkuCode : key.ProductSkuId.ToString();
        return new BusinessRuleViolationException(
            message ?? string.Format(CultureInfo.InvariantCulture,
                "Not enough stock of {0} in {1}: the operation would leave {2:0.####} available.",
                sku, warehouse?.WarehouseName ?? "the warehouse", stock.AvailableQuantity),
            "insufficient_stock",
            new { productSkuId = key.ProductSkuId, skuCode = sku, warehouseId = key.WarehouseId, resultingAvailable = stock.AvailableQuantity });
    }
}
