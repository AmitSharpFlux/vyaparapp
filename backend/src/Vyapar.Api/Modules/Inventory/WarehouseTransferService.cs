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
/// Moves good stock between warehouses. Completing a transfer posts, in one transaction, the deduction from the
/// source and the addition to the destination; a transfer beyond available stock is refused unless the shop allows
/// negative stock. Pending transfers can be completed later or cancelled; completed transfers are history.
/// </summary>
public sealed class WarehouseTransferService(
    IInventoryRepository inventory,
    IBillingRepository billing,
    InventoryContext context,
    InventoryLedger ledger,
    InventoryStockService stock,
    InventorySupport support,
    PermissionGuard guard)
{
    private const string NumberPrefix = "TRF-";

    public async Task<WarehouseTransferResponse> CreateAsync(WarehouseTransferRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.InventoryTransfer, ct);
        if (request.SourceWarehouseId == request.DestinationWarehouseId)
            throw new RequestValidationException(nameof(request.DestinationWarehouseId), "Choose a different destination warehouse.");
        if (request.Items.Count == 0) throw new RequestValidationException(nameof(request.Items), "Add at least one SKU.");
        if (request.Items.Select(x => x.ProductSkuId).Distinct().Count() != request.Items.Count)
            throw new RequestValidationException(nameof(request.Items), "List each SKU once.");
        if (request.Items.Any(x => !InventoryContext.ValidQuantity(x.Quantity)))
            throw new RequestValidationException(nameof(request.Items), "Enter positive quantities with at most 4 decimal places.");

        await using var transaction = await inventory.BeginTransactionAsync(ct);
        var settings = await context.RequireEnabledAsync(ct);
        var date = request.TransferDate ?? context.Today(settings);
        if (date > context.Today(settings))
            throw new RequestValidationException(nameof(request.TransferDate), "The transfer date cannot be in the future.");
        await stock.RequireActiveWarehouseAsync(request.SourceWarehouseId, ct);
        await stock.RequireActiveWarehouseAsync(request.DestinationWarehouseId, ct);
        await stock.RequireSkusAsync(request.Items.Select(x => x.ProductSkuId).ToList(), ct);
        var sequence = await billing.NextSequenceValueAsync(context.TenantId, context.ShopId, DocumentSequenceTypes.WarehouseTransfer, "all", 1, ct);
        var transfer = new WarehouseTransfer
        {
            TenantId = context.TenantId,
            ShopId = context.ShopId,
            TransferNumber = NumberPrefix + sequence.ToString("D6", CultureInfo.InvariantCulture),
            SourceWarehouseId = request.SourceWarehouseId,
            DestinationWarehouseId = request.DestinationWarehouseId,
            TransferDate = date,
            Notes = InventoryContext.Clean(request.Notes),
            CreatedByUserId = context.UserId,
            CreatedAt = context.Now,
            UpdatedAt = context.Now,
        };
        foreach (var item in request.Items)
        {
            transfer.Items.Add(new WarehouseTransferItem
            {
                TenantId = context.TenantId,
                ShopId = context.ShopId,
                WarehouseTransferId = transfer.WarehouseTransferId,
                ProductSkuId = item.ProductSkuId,
                Quantity = item.Quantity,
                CreatedAt = context.Now,
            });
        }
        inventory.Add(transfer);
        if (request.CompleteNow) await MoveAsync(transfer, settings, ct);
        await inventory.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return (await support.MapAsync([transfer], ct))[0];
    }

    public async Task<WarehouseTransferResponse> CompleteAsync(Guid transferId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.InventoryTransfer, ct);
        await using var transaction = await inventory.BeginTransactionAsync(ct);
        var transfer = await LockPendingAsync(transferId, ct);
        var settings = await context.RequireEnabledAsync(ct);
        await stock.RequireActiveWarehouseAsync(transfer.SourceWarehouseId, ct);
        await stock.RequireActiveWarehouseAsync(transfer.DestinationWarehouseId, ct);
        await MoveAsync(transfer, settings, ct);
        await inventory.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return (await support.MapAsync([transfer], ct))[0];
    }

    public async Task<WarehouseTransferResponse> CancelAsync(Guid transferId, CancelTransferRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.InventoryTransfer, ct);
        var reason = InventoryContext.Clean(request.Reason)
            ?? throw new RequestValidationException(nameof(request.Reason), "A cancellation reason is required.");
        await using var transaction = await inventory.BeginTransactionAsync(ct);
        var transfer = await LockPendingAsync(transferId, ct);
        transfer.Status = WarehouseTransferStatuses.Cancelled;
        transfer.CancelledByUserId = context.UserId;
        transfer.CancelledAt = context.Now;
        transfer.CancellationReason = reason;
        transfer.UpdatedAt = context.Now;
        await inventory.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return (await support.MapAsync([transfer], ct))[0];
    }

    public async Task<WarehouseTransferResponse> GetAsync(Guid transferId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.InventoryView, ct);
        var transfer = await inventory.GetTransferAsync(transferId, ct) ?? throw new ResourceNotFoundException("Transfer not found.");
        return (await support.MapAsync([transfer], ct))[0];
    }

    public async Task<PagedResult<WarehouseTransferResponse>> SearchAsync(InventoryDocumentListRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.InventoryView, ct);
        var (items, total) = await inventory.SearchTransfersAsync(request.Status, request.WarehouseId, request.Page, request.PageSize, ct);
        return new PagedResult<WarehouseTransferResponse>(await support.MapAsync(items, ct), request.Page, request.PageSize, total);
    }

    private async Task MoveAsync(WarehouseTransfer transfer, ShopSetting settings, CancellationToken ct)
    {
        var movements = transfer.Items.SelectMany(item => new[]
        {
            new StockMovement(item.ProductSkuId, transfer.SourceWarehouseId, StockBuckets.OnHand, -item.Quantity, InventoryTransactionTypes.WarehouseTransfer),
            new StockMovement(item.ProductSkuId, transfer.DestinationWarehouseId, StockBuckets.OnHand, item.Quantity, InventoryTransactionTypes.WarehouseTransfer),
        }).ToList();
        await ledger.PostAsync(movements, new PostingReference(
            "warehouse_transfer", transfer.WarehouseTransferId, transfer.TransferNumber, WarehouseTransferId: transfer.WarehouseTransferId,
            TransactionDate: transfer.TransferDate, Remarks: transfer.Notes), settings, ct);
        transfer.Status = WarehouseTransferStatuses.Completed;
        transfer.CompletedByUserId = context.UserId;
        transfer.CompletedAt = context.Now;
        transfer.UpdatedAt = context.Now;
    }

    private async Task<WarehouseTransfer> LockPendingAsync(Guid transferId, CancellationToken ct)
    {
        await inventory.LockTransferAsync(transferId, ct);
        var transfer = await inventory.GetTransferAsync(transferId, ct) ?? throw new ResourceNotFoundException("Transfer not found.");
        if (transfer.Status != WarehouseTransferStatuses.Pending)
            throw new BusinessRuleViolationException($"Transfer {transfer.TransferNumber} is already {transfer.Status}.", "transfer_not_pending");
        return transfer;
    }
}
