using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Inventory.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Inventory;
using Vyapar.Domain.Entities.Inventory;
using Vyapar.Domain.Entities.Shops;

namespace Vyapar.Api.Modules.Inventory;

/// <summary>Warehouses (storage locations) of the shop and the shop's inventory settings.</summary>
public sealed class WarehouseService(IInventoryRepository inventory, InventoryContext context, PermissionGuard guard)
{
    public async Task<IReadOnlyList<WarehouseResponse>> ListAsync(bool includeInactive, CancellationToken ct)
    {
        await guard.RequireAnyAsync(ct, PermissionCodes.InventoryView, PermissionCodes.InventoryManage);
        var settings = await context.SettingsAsync(ct);
        return (await inventory.GetWarehousesAsync(includeInactive, ct)).Select(x => InventorySupport.Map(x, settings.DefaultWarehouseId)).ToList();
    }

    public async Task<WarehouseResponse> GetAsync(Guid warehouseId, CancellationToken ct)
    {
        await guard.RequireAnyAsync(ct, PermissionCodes.InventoryView, PermissionCodes.InventoryManage);
        var settings = await context.SettingsAsync(ct);
        return InventorySupport.Map(await RequireAsync(warehouseId, ct), settings.DefaultWarehouseId);
    }

    public async Task<WarehouseResponse> CreateAsync(WarehouseRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.InventoryManage, ct);
        var code = await ValidateAsync(request, null, ct);
        await using var transaction = await inventory.BeginTransactionAsync(ct);
        var settings = await context.SettingsAsync(ct);
        var warehouse = new Warehouse
        {
            TenantId = context.TenantId,
            ShopId = context.ShopId,
            WarehouseCode = code,
            WarehouseName = request.WarehouseName.Trim(),
            CreatedByUserId = context.UserId,
            CreatedAt = context.Now,
            UpdatedAt = context.Now,
        };
        Apply(warehouse, request);
        inventory.Add(warehouse);
        await inventory.SaveChangesAsync(ct);
        if (settings.DefaultWarehouseId is null)
        {
            // The first warehouse becomes the default.
            settings.DefaultWarehouseId = warehouse.WarehouseId;
            settings.UpdatedAt = context.Now;
            await inventory.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
        return InventorySupport.Map(warehouse, settings.DefaultWarehouseId);
    }

    public async Task<WarehouseResponse> UpdateAsync(Guid warehouseId, WarehouseRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.InventoryManage, ct);
        var warehouse = await RequireAsync(warehouseId, ct);
        warehouse.WarehouseCode = await ValidateAsync(request, warehouseId, ct);
        warehouse.WarehouseName = request.WarehouseName.Trim();
        Apply(warehouse, request);
        warehouse.UpdatedAt = context.Now;
        await inventory.SaveChangesAsync(ct);
        return InventorySupport.Map(warehouse, (await context.SettingsAsync(ct)).DefaultWarehouseId);
    }

    public async Task<WarehouseResponse> SetActiveAsync(Guid warehouseId, bool active, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.InventoryManage, ct);
        await using var transaction = await inventory.BeginTransactionAsync(ct);
        await inventory.LockShopSettingsAsync(context.TenantId, context.ShopId, ct);
        var settings = await context.SettingsAsync(ct);
        var warehouse = await RequireAsync(warehouseId, ct);
        if (!active)
        {
            if (settings.DefaultWarehouseId == warehouseId)
                throw new BusinessRuleViolationException("Choose another default warehouse before deactivating this one.", "default_warehouse_required");
            if (await inventory.WarehouseHasStockAsync(warehouseId, ct))
                throw new BusinessRuleViolationException("Move or write off the stock in this warehouse before deactivating it.", "warehouse_has_stock");
        }
        warehouse.IsActive = active;
        warehouse.UpdatedAt = context.Now;
        await inventory.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return InventorySupport.Map(warehouse, settings.DefaultWarehouseId);
    }

    public async Task<InventorySettingsResponse> GetSettingsAsync(CancellationToken ct)
    {
        await guard.RequireAnyAsync(ct, PermissionCodes.InventoryView, PermissionCodes.InventoryManage, PermissionCodes.ShopSettingsManage);
        return await MapSettingsAsync(await context.SettingsAsync(ct), ct);
    }

    public async Task<InventorySettingsResponse> UpdateSettingsAsync(InventorySettingsRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAnyAsync(ct, PermissionCodes.InventoryManage, PermissionCodes.ShopSettingsManage);
        if (!StockValuationMethods.IsKnown(request.StockValuationMethod))
            throw new RequestValidationException(nameof(request.StockValuationMethod), "Choose fifo or weighted_average.");
        if (request.AllowNegativeStock && !request.InventoryEnabled)
            throw new RequestValidationException(nameof(request.AllowNegativeStock), "Negative stock applies only when inventory management is enabled.");
        await using var transaction = await inventory.BeginTransactionAsync(ct);
        await inventory.LockShopSettingsAsync(context.TenantId, context.ShopId, ct);
        var settings = await context.SettingsAsync(ct);
        if (request.DefaultWarehouseId is Guid warehouseId)
        {
            var warehouse = await RequireAsync(warehouseId, ct);
            if (!warehouse.IsActive)
                throw new BusinessRuleViolationException("The default warehouse must be active.", "warehouse_inactive");
            settings.DefaultWarehouseId = warehouseId;
        }
        settings.InventoryEnabled = request.InventoryEnabled;
        settings.AllowNegativeStock = request.AllowNegativeStock;
        settings.LowStockAlertsEnabled = request.LowStockAlertsEnabled;
        settings.ReserveStockOnConfirmation = request.ReserveStockOnConfirmation;
        settings.RequireAdjustmentApproval = request.RequireAdjustmentApproval;
        settings.StockValuationMethod = request.StockValuationMethod;
        await EnsureDefaultWarehouseAsync(settings, ct);
        settings.UpdatedAt = context.Now;
        await inventory.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await MapSettingsAsync(settings, ct);
    }

    /// <summary>Gives a shop that tracks inventory its default warehouse (see <see cref="InventoryContext.DefaultWarehouseAsync"/>).</summary>
    public async Task EnsureDefaultWarehouseAsync(ShopSetting settings, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.InventoryEnabled) await context.DefaultWarehouseAsync(settings, ct);
    }

    private async Task<InventorySettingsResponse> MapSettingsAsync(ShopSetting settings, CancellationToken ct)
    {
        var warehouse = settings.DefaultWarehouseId is Guid id ? await inventory.GetWarehouseAsync(id, ct) : null;
        return new InventorySettingsResponse(settings.InventoryEnabled, settings.AllowNegativeStock, settings.LowStockAlertsEnabled,
            settings.ReserveStockOnConfirmation, settings.RequireAdjustmentApproval, settings.StockValuationMethod,
            settings.DefaultWarehouseId, warehouse?.WarehouseName);
    }

    private async Task<Warehouse> RequireAsync(Guid warehouseId, CancellationToken ct) =>
        await inventory.GetWarehouseAsync(warehouseId, ct) ?? throw new ResourceNotFoundException("Warehouse not found.");

    private async Task<string> ValidateAsync(WarehouseRequest request, Guid? exceptId, CancellationToken ct)
    {
        var code = request.WarehouseCode.Trim().ToUpperInvariant();
        if (code.Length is 0 or > 20 || code.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '_' and not '-'))
            throw new RequestValidationException(nameof(request.WarehouseCode), "Use 1-20 letters, digits, '_' or '-'.");
        if (string.IsNullOrWhiteSpace(request.WarehouseName))
            throw new RequestValidationException(nameof(request.WarehouseName), "Enter the warehouse name.");
        if (await inventory.WarehouseCodeExistsAsync(code, exceptId, ct))
            throw new BusinessRuleViolationException("Another warehouse already uses this code.", "duplicate_warehouse_code");
        return code;
    }

    private static void Apply(Warehouse warehouse, WarehouseRequest request)
    {
        warehouse.AddressLine1 = InventoryContext.Clean(request.AddressLine1);
        warehouse.AddressLine2 = InventoryContext.Clean(request.AddressLine2);
        warehouse.City = InventoryContext.Clean(request.City);
        warehouse.State = InventoryContext.Clean(request.State);
        warehouse.PostalCode = InventoryContext.Clean(request.PostalCode);
        warehouse.ContactName = InventoryContext.Clean(request.ContactName);
        warehouse.ContactPhone = InventoryContext.Clean(request.ContactPhone);
        warehouse.ContactEmail = InventoryContext.Clean(request.ContactEmail);
    }
}
