using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vyapar.Api.Modules.Orders.DTOs;
using Vyapar.Application.Common.Models;

namespace Vyapar.Api.Modules.Orders;

[ApiController, Authorize, Route("api/v1/orders")]
public sealed class OrderController(OrderService orders) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<OrderListItemResponse>>> Search([FromQuery] OrderListRequest request, CancellationToken ct) =>
        Ok(await orders.SearchAsync(request, ct));

    [HttpPost]
    public async Task<ActionResult<OrderResponse>> CreateDraft(CreateOrderRequest request, CancellationToken ct)
    {
        var order = await orders.CreateDraftAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { orderId = order.OrderId }, order);
    }

    [HttpGet("{orderId:guid}")]
    public async Task<ActionResult<OrderResponse>> Get(Guid orderId, CancellationToken ct) =>
        Ok(await orders.GetAsync(orderId, ct));

    [HttpPut("{orderId:guid}")]
    public async Task<ActionResult<OrderResponse>> UpdateDraft(Guid orderId, UpdateDraftOrderRequest request, CancellationToken ct) =>
        Ok(await orders.UpdateDraftAsync(orderId, request, ct));

    [HttpPost("{orderId:guid}/items")]
    public async Task<ActionResult<OrderResponse>> AddItem(Guid orderId, OrderItemRequest request, CancellationToken ct) =>
        Ok(await orders.AddItemAsync(orderId, request, ct));

    [HttpPut("{orderId:guid}/items/{itemId:guid}")]
    public async Task<ActionResult<OrderResponse>> UpdateItem(Guid orderId, Guid itemId, OrderItemRequest request, CancellationToken ct) =>
        Ok(await orders.UpdateItemAsync(orderId, itemId, request, ct));

    [HttpDelete("{orderId:guid}/items/{itemId:guid}")]
    public async Task<ActionResult<OrderResponse>> RemoveItem(Guid orderId, Guid itemId, CancellationToken ct) =>
        Ok(await orders.RemoveItemAsync(orderId, itemId, ct));

    [HttpPost("{orderId:guid}/submit")]
    public async Task<ActionResult<OrderResponse>> Submit(Guid orderId, OrderStatusRequest request, CancellationToken ct) =>
        Ok(await orders.SubmitAsync(orderId, request, ct));

    [HttpPost("{orderId:guid}/confirm")]
    public async Task<ActionResult<OrderResponse>> Confirm(Guid orderId, OrderStatusRequest request, CancellationToken ct) =>
        Ok(await orders.ConfirmAsync(orderId, request, ct));

    [HttpPost("{orderId:guid}/reject")]
    public async Task<ActionResult<OrderResponse>> Reject(Guid orderId, OrderStatusRequest request, CancellationToken ct) =>
        Ok(await orders.RejectAsync(orderId, request, ct));

    [HttpPut("{orderId:guid}/status/{status}")]
    public async Task<ActionResult<OrderResponse>> ChangeStatus(Guid orderId, string status, OrderStatusRequest request, CancellationToken ct) =>
        Ok(await orders.ChangeStatusAsync(orderId, status, request, ct));

    [HttpPost("{orderId:guid}/cancel")]
    public async Task<ActionResult<OrderResponse>> Cancel(Guid orderId, CancelOrderRequest request, CancellationToken ct) =>
        Ok(await orders.CancelAsync(orderId, request, ct));

    [HttpGet("{orderId:guid}/status-history")]
    public async Task<ActionResult<IReadOnlyList<OrderStatusHistoryResponse>>> StatusHistory(Guid orderId, CancellationToken ct) =>
        Ok(await orders.GetStatusHistoryAsync(orderId, ct));

    [HttpGet("{orderId:guid}/transitions")]
    public async Task<ActionResult<OrderStatusTransitionResponse>> Transitions(Guid orderId, CancellationToken ct) =>
        Ok(await orders.GetTransitionsAsync(orderId, ct));
}
