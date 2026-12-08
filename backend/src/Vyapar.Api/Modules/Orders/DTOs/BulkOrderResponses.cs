using System.Text.Json;
using Vyapar.Application.Common.Models;

namespace Vyapar.Api.Modules.Orders.DTOs;

public sealed record BulkOrderLineProgressResponse(
    Guid OrderItemId,
    Guid ProductSkuId,
    string ProductName,
    string SkuCode,
    string Unit,
    decimal OrderedQuantity,
    decimal FulfilledQuantity,
    decimal RemainingQuantity,
    decimal ReservedQuantity);

public sealed record OrderFulfillmentItemResponse(
    Guid OrderFulfillmentItemId,
    Guid OrderItemId,
    Guid ProductSkuId,
    string ProductName,
    string SkuCode,
    string Unit,
    decimal PlannedQuantity,
    decimal FulfilledQuantity,
    decimal UnitPrice,
    JsonElement? PriceSnapshot,
    JsonElement? TaxSnapshot);

public sealed record OrderFulfillmentResponse(
    Guid OrderFulfillmentId,
    Guid OrderId,
    int FulfillmentNumber,
    DateOnly? ScheduledDate,
    DateOnly? FulfilledDate,
    string FulfillmentType,
    string Status,
    Guid CreatedByUserId,
    Guid? HandledByUserId,
    Guid? CancelledByUserId,
    string? Notes,
    string? CancellationReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? CancelledAt,
    IReadOnlyList<OrderFulfillmentItemResponse> Items);

public sealed record BulkOrderAmendmentItemResponse(
    Guid BulkOrderAmendmentItemId,
    Guid OrderItemId,
    decimal PreviousQuantity,
    decimal? RequestedQuantity,
    decimal PreviousUnitPrice,
    decimal? RequestedUnitPrice,
    JsonElement PreviousSnapshot,
    JsonElement? ApprovedSnapshot);

public sealed record BulkOrderAmendmentResponse(
    Guid BulkOrderAmendmentId,
    Guid OrderId,
    string Status,
    string Reason,
    Guid RequestedByUserId,
    DateTimeOffset RequestedAt,
    Guid? ReviewedByUserId,
    DateTimeOffset? ReviewedAt,
    string? ReviewRemark,
    IReadOnlyList<BulkOrderAmendmentItemResponse> Items);

public sealed record BulkOrderResponse(
    OrderResponse Order,
    decimal FulfillmentProgressPercent,
    bool RemainingClosed,
    IReadOnlyList<BulkOrderLineProgressResponse> Items,
    IReadOnlyList<OrderFulfillmentResponse> Fulfillments,
    IReadOnlyList<BulkOrderAmendmentResponse> Amendments);

public sealed record BulkOrderPageResponse(
    IReadOnlyList<OrderListItemResponse> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages)
{
    public static BulkOrderPageResponse From(PagedResult<OrderListItemResponse> page) =>
        new(page.Items, page.Page, page.PageSize, page.TotalCount, page.TotalPages);
}
