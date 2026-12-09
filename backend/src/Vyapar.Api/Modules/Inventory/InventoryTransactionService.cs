using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Inventory.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Common.Models;
using Vyapar.Application.Inventory;
using Vyapar.Domain.Entities.Inventory;

namespace Vyapar.Api.Modules.Inventory;

/// <summary>The stock movement history (read only: transactions are never changed).</summary>
public sealed class InventoryTransactionService(IInventoryRepository inventory, InventorySupport support, PermissionGuard guard)
{
    public async Task<PagedResult<InventoryTransactionResponse>> SearchAsync(TransactionListRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.InventoryView, ct);
        if (request.TransactionType is not null && !InventoryTransactionTypes.All.Contains(request.TransactionType))
            throw new RequestValidationException(nameof(request.TransactionType), "Unknown transaction type.");
        if (request.FromDate is DateOnly from && request.ToDate is DateOnly to && from > to)
            throw new RequestValidationException(nameof(request.FromDate), "Start date must not be after end date.");
        var (items, total) = await inventory.SearchTransactionsAsync(new TransactionSearchCriteria(
            request.WarehouseId, request.ProductSkuId, request.TransactionType, request.OrderId, request.SalesReturnId,
            request.FromDate, request.ToDate, request.Page, request.PageSize), ct);
        return new PagedResult<InventoryTransactionResponse>(await support.MapAsync(items, ct), request.Page, request.PageSize, total);
    }
}
