using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vyapar.Api.Modules.Orders.DTOs;

namespace Vyapar.Api.Modules.Orders;

[ApiController, Authorize, Route("api/v1/bulk-orders")]
public sealed class BulkOrderController(
    BulkOrderService bulkOrders,
    OrderFulfillmentService fulfillments,
    BulkOrderAmendmentService amendments) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<BulkOrderPageResponse>> Search([FromQuery] OrderListRequest request, CancellationToken ct) =>
        Ok(await bulkOrders.SearchAsync(request, ct));

    [HttpPost]
    public async Task<ActionResult<BulkOrderResponse>> CreateDraft(CreateOrderRequest request, CancellationToken ct)
    {
        var order = await bulkOrders.CreateDraftAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { orderId = order.Order.OrderId }, order);
    }

    [HttpGet("{orderId:guid}")]
    public async Task<ActionResult<BulkOrderResponse>> Get(Guid orderId, CancellationToken ct) =>
        Ok(await bulkOrders.GetAsync(orderId, ct));

    [HttpPut("{orderId:guid}")]
    public async Task<ActionResult<BulkOrderResponse>> UpdateDraft(Guid orderId, UpdateDraftOrderRequest request, CancellationToken ct) =>
        Ok(await bulkOrders.UpdateDraftAsync(orderId, request, ct));

    [HttpGet("{orderId:guid}/remaining")]
    public async Task<ActionResult<IReadOnlyList<BulkOrderLineProgressResponse>>> Remaining(Guid orderId, CancellationToken ct) =>
        Ok(await fulfillments.GetRemainingAsync(orderId, ct));

    [HttpPost("{orderId:guid}/close-remaining")]
    public async Task<ActionResult<BulkOrderResponse>> CloseRemaining(
        Guid orderId, CloseBulkOrderRemainderRequest request, CancellationToken ct) =>
        Ok(await fulfillments.CloseRemainingAsync(orderId, request, ct));

    [HttpGet("{orderId:guid}/fulfillments")]
    public async Task<ActionResult<IReadOnlyList<OrderFulfillmentResponse>>> FulfillmentHistory(Guid orderId, CancellationToken ct) =>
        Ok(await fulfillments.GetHistoryAsync(orderId, ct));

    [HttpPost("{orderId:guid}/fulfillments")]
    public async Task<ActionResult<OrderFulfillmentResponse>> ScheduleFulfillment(
        Guid orderId, ScheduleOrderFulfillmentRequest request, CancellationToken ct) =>
        Ok(await fulfillments.ScheduleAsync(orderId, request, ct));

    [HttpPut("{orderId:guid}/fulfillments/{fulfillmentId:guid}")]
    public async Task<ActionResult<OrderFulfillmentResponse>> UpdateFulfillment(
        Guid orderId, Guid fulfillmentId, UpdateOrderFulfillmentRequest request, CancellationToken ct) =>
        Ok(await fulfillments.UpdateAsync(orderId, fulfillmentId, request, ct));

    [HttpPost("{orderId:guid}/fulfillments/{fulfillmentId:guid}/start")]
    public async Task<ActionResult<OrderFulfillmentResponse>> StartFulfillment(
        Guid orderId, Guid fulfillmentId, CancellationToken ct) =>
        Ok(await fulfillments.StartAsync(orderId, fulfillmentId, ct));

    [HttpPost("{orderId:guid}/fulfillments/{fulfillmentId:guid}/record")]
    public async Task<ActionResult<OrderFulfillmentResponse>> RecordFulfillment(
        Guid orderId, Guid fulfillmentId, RecordOrderFulfillmentRequest request, CancellationToken ct) =>
        Ok(await fulfillments.RecordAsync(orderId, fulfillmentId, request, ct));

    [HttpPost("{orderId:guid}/fulfillments/{fulfillmentId:guid}/cancel")]
    public async Task<ActionResult<OrderFulfillmentResponse>> CancelFulfillment(
        Guid orderId, Guid fulfillmentId, CancelOrderFulfillmentRequest request, CancellationToken ct) =>
        Ok(await fulfillments.CancelAsync(orderId, fulfillmentId, request, ct));

    [HttpGet("{orderId:guid}/amendments")]
    public async Task<ActionResult<IReadOnlyList<BulkOrderAmendmentResponse>>> AmendmentHistory(Guid orderId, CancellationToken ct) =>
        Ok(await amendments.GetHistoryAsync(orderId, ct));

    [HttpPost("{orderId:guid}/amendments")]
    public async Task<ActionResult<BulkOrderAmendmentResponse>> RequestAmendment(
        Guid orderId, RequestBulkOrderAmendmentRequest request, CancellationToken ct) =>
        Ok(await amendments.RequestAsync(orderId, request, ct));

    [HttpPost("{orderId:guid}/amendments/{amendmentId:guid}/approve")]
    public async Task<ActionResult<BulkOrderAmendmentResponse>> ApproveAmendment(
        Guid orderId, Guid amendmentId, ReviewBulkOrderAmendmentRequest request, CancellationToken ct) =>
        Ok(await amendments.ApproveAsync(orderId, amendmentId, request, ct));

    [HttpPost("{orderId:guid}/amendments/{amendmentId:guid}/reject")]
    public async Task<ActionResult<BulkOrderAmendmentResponse>> RejectAmendment(
        Guid orderId, Guid amendmentId, RejectBulkOrderAmendmentRequest request, CancellationToken ct) =>
        Ok(await amendments.RejectAsync(orderId, amendmentId, request, ct));
}
