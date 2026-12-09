using System.Globalization;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Inventory.DTOs;
using Vyapar.Application.Billing;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Common.Models;
using Vyapar.Application.Inventory;
using Vyapar.Domain.Entities.Billing;
using Vyapar.Domain.Entities.Inventory;
using Vyapar.Domain.Entities.Shops;

namespace Vyapar.Api.Modules.Inventory;

/// <summary>
/// Stock corrections: physical counts, increases, decreases, marking good stock damaged or defective, and supplier
/// returns. Anything that reduces stock is sensitive: when the shop requires approval it waits for a user with
/// <c>inventory.adjustments.approve</c>; everything else is applied at once. Applying an adjustment posts ledger
/// transactions, so earlier history is never rewritten.
/// </summary>
public sealed class StockAdjustmentService(
    IInventoryRepository inventory,
    IBillingRepository billing,
    InventoryContext context,
    InventoryLedger ledger,
    InventoryStockService stock,
    InventorySupport support,
    PermissionGuard guard)
{
    private const string NumberPrefix = "ADJ-";

    public async Task<StockAdjustmentResponse> CreateAsync(StockAdjustmentRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.InventoryAdjust, ct);
        var type = request.AdjustmentType.Trim();
        if (!InventoryAdjustmentTypes.IsKnown(type))
            throw new RequestValidationException(nameof(request.AdjustmentType), "Unknown adjustment type.");
        var bucket = request.StockBucket ?? StockBuckets.OnHand;
        if (type is InventoryAdjustmentTypes.MarkDamaged or InventoryAdjustmentTypes.MarkDefective && bucket != StockBuckets.OnHand)
            throw new RequestValidationException(nameof(request.StockBucket), "Only good stock can be marked damaged or defective.");
        if (type == InventoryAdjustmentTypes.PhysicalCount)
        {
            if (request.CountedQuantity is not decimal counted || counted < 0 || decimal.Round(counted, 4) != counted || request.Quantity is not null)
                throw new RequestValidationException(nameof(request.CountedQuantity), "Enter the counted quantity (zero or more, up to 4 decimal places).");
        }
        else if (request.Quantity is not decimal quantity || !InventoryContext.ValidQuantity(quantity) || request.CountedQuantity is not null)
        {
            throw new RequestValidationException(nameof(request.Quantity), "Enter a positive quantity with at most 4 decimal places.");
        }
        if (request.UnitCost is decimal cost && decimal.Round(cost, 4) != cost)
            throw new RequestValidationException(nameof(request.UnitCost), "Use at most 4 decimal places.");
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new RequestValidationException(nameof(request.Reason), "A reason is required.");

        await using var transaction = await inventory.BeginTransactionAsync(ct);
        var settings = await context.RequireEnabledAsync(ct);
        await stock.RequireActiveWarehouseAsync(request.WarehouseId, ct);
        await stock.RequireSkusAsync([request.ProductSkuId], ct);
        var rows = await inventory.LockStockAsync(context.TenantId, context.ShopId, [new StockKey(request.ProductSkuId, request.WarehouseId)], ct);
        var current = rows.Values.Single().Get(bucket);
        var sequence = await billing.NextSequenceValueAsync(context.TenantId, context.ShopId, DocumentSequenceTypes.InventoryAdjustment, "all", 1, ct);
        var adjustment = new InventoryAdjustment
        {
            TenantId = context.TenantId,
            ShopId = context.ShopId,
            AdjustmentNumber = NumberPrefix + sequence.ToString("D6", CultureInfo.InvariantCulture),
            WarehouseId = request.WarehouseId,
            ProductSkuId = request.ProductSkuId,
            AdjustmentType = type,
            StockBucket = bucket,
            Quantity = type == InventoryAdjustmentTypes.PhysicalCount ? null : request.Quantity,
            CountedQuantity = type == InventoryAdjustmentTypes.PhysicalCount ? request.CountedQuantity : null,
            SystemQuantity = current,
            UnitCost = request.UnitCost,
            Reason = request.Reason.Trim(),
            Remarks = InventoryContext.Clean(request.Remarks),
            RequestedByUserId = context.UserId,
            RequestedAt = context.Now,
            UpdatedAt = context.Now,
        };
        adjustment.RequiresApproval = settings.RequireAdjustmentApproval && ReducesStock(adjustment, current);
        inventory.Add(adjustment);
        if (!adjustment.RequiresApproval)
        {
            await ApplyAsync(adjustment, settings, null, ct);
        }
        await inventory.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return (await support.MapAsync([adjustment], ct))[0];
    }

    public async Task<StockAdjustmentResponse> ApproveAsync(Guid adjustmentId, InventoryDecisionRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.InventoryAdjustmentsApprove, ct);
        await using var transaction = await inventory.BeginTransactionAsync(ct);
        var adjustment = await LockPendingAsync(adjustmentId, ct);
        var settings = await context.RequireEnabledAsync(ct);
        await ApplyAsync(adjustment, settings, InventoryContext.Clean(request.Remarks), ct);
        await inventory.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return (await support.MapAsync([adjustment], ct))[0];
    }

    public async Task<StockAdjustmentResponse> RejectAsync(Guid adjustmentId, InventoryDecisionRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.InventoryAdjustmentsApprove, ct);
        var remarks = InventoryContext.Clean(request.Remarks)
            ?? throw new RequestValidationException(nameof(request.Remarks), "A rejection reason is required.");
        return await DecideAsync(adjustmentId, InventoryAdjustmentStatuses.Rejected, remarks, ct);
    }

    public async Task<StockAdjustmentResponse> CancelAsync(Guid adjustmentId, InventoryDecisionRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.InventoryAdjust, ct);
        return await DecideAsync(adjustmentId, InventoryAdjustmentStatuses.Cancelled, InventoryContext.Clean(request.Remarks), ct);
    }

    public async Task<StockAdjustmentResponse> GetAsync(Guid adjustmentId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.InventoryView, ct);
        var adjustment = await inventory.GetAdjustmentAsync(adjustmentId, ct) ?? throw new ResourceNotFoundException("Adjustment not found.");
        return (await support.MapAsync([adjustment], ct))[0];
    }

    public async Task<PagedResult<StockAdjustmentResponse>> SearchAsync(InventoryDocumentListRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.InventoryView, ct);
        var (items, total) = await inventory.SearchAdjustmentsAsync(request.Status, request.WarehouseId, request.Page, request.PageSize, ct);
        return new PagedResult<StockAdjustmentResponse>(await support.MapAsync(items, ct), request.Page, request.PageSize, total);
    }

    private async Task<StockAdjustmentResponse> DecideAsync(Guid adjustmentId, string status, string? remarks, CancellationToken ct)
    {
        await using var transaction = await inventory.BeginTransactionAsync(ct);
        var adjustment = await LockPendingAsync(adjustmentId, ct);
        adjustment.Status = status;
        adjustment.DecidedByUserId = context.UserId;
        adjustment.DecidedAt = context.Now;
        adjustment.DecisionRemarks = remarks;
        adjustment.UpdatedAt = context.Now;
        await inventory.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return (await support.MapAsync([adjustment], ct))[0];
    }

    private async Task<InventoryAdjustment> LockPendingAsync(Guid adjustmentId, CancellationToken ct)
    {
        await inventory.LockAdjustmentAsync(adjustmentId, ct);
        var adjustment = await inventory.GetAdjustmentAsync(adjustmentId, ct) ?? throw new ResourceNotFoundException("Adjustment not found.");
        if (adjustment.Status != InventoryAdjustmentStatuses.PendingApproval)
            throw new BusinessRuleViolationException($"Adjustment {adjustment.AdjustmentNumber} is already {adjustment.Status.Replace('_', ' ')}.", "adjustment_not_pending");
        return adjustment;
    }

    /// <summary>Posts the adjustment against the stock as it is now (a count is re-evaluated at approval time).</summary>
    private async Task ApplyAsync(InventoryAdjustment adjustment, ShopSetting settings, string? remarks, CancellationToken ct)
    {
        var rows = await inventory.LockStockAsync(context.TenantId, context.ShopId, [new StockKey(adjustment.ProductSkuId, adjustment.WarehouseId)], ct);
        var current = rows.Values.Single().Get(adjustment.StockBucket);
        var quantity = adjustment.Quantity ?? 0;
        var sku = adjustment.ProductSkuId;
        var warehouse = adjustment.WarehouseId;
        var note = $"{adjustment.Reason}{(adjustment.Remarks is null ? "" : " · " + adjustment.Remarks)}";
        var movements = adjustment.AdjustmentType switch
        {
            InventoryAdjustmentTypes.PhysicalCount =>
                [new StockMovement(sku, warehouse, adjustment.StockBucket, adjustment.CountedQuantity!.Value - current, InventoryTransactionTypes.StockAdjustment,
                    adjustment.StockBucket == StockBuckets.OnHand ? adjustment.UnitCost : null, Remarks: note)],
            InventoryAdjustmentTypes.Increase =>
                [new StockMovement(sku, warehouse, adjustment.StockBucket, quantity, InventoryTransactionTypes.StockAdjustment,
                    adjustment.StockBucket == StockBuckets.OnHand ? adjustment.UnitCost : null, Remarks: note)],
            InventoryAdjustmentTypes.Decrease =>
                [new StockMovement(sku, warehouse, adjustment.StockBucket, -quantity, InventoryTransactionTypes.StockAdjustment, Remarks: note)],
            InventoryAdjustmentTypes.MarkDamaged =>
                [new StockMovement(sku, warehouse, StockBuckets.OnHand, -quantity, InventoryTransactionTypes.Damage, Remarks: note),
                 new StockMovement(sku, warehouse, StockBuckets.Damaged, quantity, InventoryTransactionTypes.Damage, Remarks: note)],
            InventoryAdjustmentTypes.MarkDefective =>
                [new StockMovement(sku, warehouse, StockBuckets.OnHand, -quantity, InventoryTransactionTypes.Damage, Remarks: note),
                 new StockMovement(sku, warehouse, StockBuckets.Defective, quantity, InventoryTransactionTypes.Damage, Remarks: note)],
            InventoryAdjustmentTypes.SupplierReturn =>
                new List<StockMovement> { new(sku, warehouse, adjustment.StockBucket, -quantity, InventoryTransactionTypes.SupplierReturn, Remarks: note) },
            _ => throw new InvalidOperationException("Unknown adjustment type."),
        };
        await ledger.PostAsync(movements, new PostingReference(
            "inventory_adjustment", adjustment.InventoryAdjustmentId, adjustment.AdjustmentNumber,
            InventoryAdjustmentId: adjustment.InventoryAdjustmentId), settings, ct);
        adjustment.AppliedQuantityChange = movements.Where(x => x.Bucket == adjustment.StockBucket).Sum(x => x.Quantity);
        adjustment.Status = InventoryAdjustmentStatuses.Applied;
        adjustment.DecidedByUserId = context.UserId;
        adjustment.DecidedAt = context.Now;
        adjustment.DecisionRemarks = remarks;
        adjustment.UpdatedAt = context.Now;
    }

    private static bool ReducesStock(InventoryAdjustment adjustment, decimal current) => adjustment.AdjustmentType switch
    {
        InventoryAdjustmentTypes.Increase => false,
        InventoryAdjustmentTypes.PhysicalCount => adjustment.CountedQuantity < current,
        _ => true,
    };
}
