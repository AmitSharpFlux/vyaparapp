using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Orders.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Common.Models;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Application.Orders;

namespace Vyapar.Api.Modules.Orders;

public sealed class BulkOrderService(
    OrderService orders,
    IOrderRepository repository,
    PermissionGuard guard,
    ITenantContext tenant)
{
    public async Task<BulkOrderResponse> CreateDraftAsync(CreateOrderRequest request, CancellationToken ct)
    {
        var created = await orders.CreateBulkDraftAsync(request, ct);
        return await GetAsync(created.OrderId, ct);
    }

    public async Task<BulkOrderResponse> UpdateDraftAsync(
        Guid orderId, UpdateDraftOrderRequest request, CancellationToken ct)
    {
        _ = await RequireBulkOrderAsync(orderId, ct);
        _ = await orders.UpdateDraftAsync(orderId, request, ct);
        return await GetAsync(orderId, ct);
    }

    public async Task<BulkOrderResponse> GetAsync(Guid orderId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.OrdersView, ct);
        var order = await RequireBulkOrderAsync(orderId, ct);
        var orderResponse = await orders.GetAsync(orderId, ct);
        var itemById = order.Items.ToDictionary(x => x.OrderItemId);
        var progress = order.Items.Select(item =>
        {
            var fulfilled = FulfilledQuantity(order, item.OrderItemId);
            return new BulkOrderLineProgressResponse(
                item.OrderItemId, item.ProductSkuId, item.ProductNameSnapshot, item.SkuCodeSnapshot,
                item.UnitNameSnapshot, item.Quantity, fulfilled, Math.Max(0, item.Quantity - fulfilled),
                ReservedQuantity(order, item.OrderItemId));
        }).ToList();
        var percent = progress.Count == 0
            ? 0
            : decimal.Round(progress.Average(x => x.OrderedQuantity == 0 ? 0 : x.FulfilledQuantity / x.OrderedQuantity * 100m), 2);

        return new BulkOrderResponse(
            orderResponse,
            percent,
            order.RemainingClosedAt is not null,
            progress,
            order.Fulfillments.OrderBy(x => x.FulfillmentNumber).Select(fulfillment =>
                OrderFulfillmentService.Map(fulfillment, itemById)).ToList(),
            order.BulkAmendments.OrderByDescending(x => x.RequestedAt).Select(amendment =>
                BulkOrderAmendmentService.Map(amendment)).ToList());
    }

    public async Task<BulkOrderPageResponse> SearchAsync(OrderListRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var bulkRequest = new OrderListRequest
        {
            OrderNumber = request.OrderNumber,
            Customer = request.Customer,
            Status = request.Status,
            PaymentStatus = request.PaymentStatus,
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            Page = request.Page,
            PageSize = request.PageSize,
            IsBulkOrder = true,
        };
        var page = await orders.SearchAsync(bulkRequest, ct);
        return BulkOrderPageResponse.From(page);
    }

    public async Task<IReadOnlyList<BulkOrderAmendmentResponse>> GetAmendmentsAsync(Guid orderId, CancellationToken ct)
    {
        var order = await RequireBulkOrderAsync(orderId, ct);
        await guard.RequireAsync(PermissionCodes.OrdersView, ct);
        return order.BulkAmendments.OrderByDescending(x => x.RequestedAt)
            .Select(BulkOrderAmendmentService.Map).ToList();
    }

    public async Task<BulkOrderResponse> RefreshAsync(Guid orderId, CancellationToken ct) =>
        await GetAsync(orderId, ct);

    private async Task<Domain.Entities.Orders.Order> RequireBulkOrderAsync(Guid orderId, CancellationToken ct)
    {
        var order = await repository.GetBulkOrderAsync(orderId, ct)
            ?? throw new ResourceNotFoundException("Bulk order not found.");
        if (order.TenantId != tenant.CurrentTenantId || order.ShopId != tenant.CurrentShopId)
            throw new ResourceNotFoundException("Bulk order not found.");
        return order;
    }

    private static decimal FulfilledQuantity(Domain.Entities.Orders.Order order, Guid orderItemId) =>
        order.Fulfillments
            .Where(x => x.Status is not Domain.Entities.Orders.OrderFulfillmentStatuses.Cancelled)
            .SelectMany(x => x.Items)
            .Where(x => x.OrderItemId == orderItemId)
            .Sum(x => x.FulfilledQuantity);

    private static decimal ReservedQuantity(Domain.Entities.Orders.Order order, Guid orderItemId) =>
        order.Fulfillments
            .Where(x => x.Status is Domain.Entities.Orders.OrderFulfillmentStatuses.Pending
                or Domain.Entities.Orders.OrderFulfillmentStatuses.Scheduled
                or Domain.Entities.Orders.OrderFulfillmentStatuses.InProgress)
            .SelectMany(x => x.Items)
            .Where(x => x.OrderItemId == orderItemId)
            .Sum(x => Math.Max(0, x.PlannedQuantity - x.FulfilledQuantity));
}
