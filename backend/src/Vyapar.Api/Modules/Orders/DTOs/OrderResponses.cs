using System.Text.Json;
using Vyapar.Application.Common.Models;
using Vyapar.Domain.Entities.Orders;

namespace Vyapar.Api.Modules.Orders.DTOs;

public sealed record OrderItemResponse(
    Guid OrderItemId,
    Guid ProductId,
    Guid ProductSkuId,
    string ProductName,
    string SkuCode,
    string? Variant,
    string? Packaging,
    string Unit,
    decimal Quantity,
    decimal BaseUnitPrice,
    decimal UnitPrice,
    decimal? OverrideUnitPrice,
    decimal DiscountPercent,
    string? AdjustmentReason,
    decimal DiscountAmount,
    decimal TaxableAmount,
    decimal GstRate,
    decimal CgstAmount,
    decimal SgstAmount,
    decimal IgstAmount,
    decimal TaxAmount,
    decimal FinalLineAmount,
    string? PricingSource,
    JsonElement? PriceSnapshot,
    JsonElement? TaxSnapshot,
    DateTimeOffset? PriceLockedAt);

public sealed record OrderStatusHistoryResponse(
    Guid OrderStatusHistoryId,
    string? PreviousStatus,
    string NewStatus,
    Guid ChangedByUserId,
    string? Remark,
    DateTimeOffset ChangedAt);

public sealed record OrderNoteResponse(
    Guid OrderNoteId,
    string Note,
    Guid CreatedByUserId,
    DateTimeOffset CreatedAt);

public sealed record OrderPriceAdjustmentResponse(
    Guid OrderPriceAdjustmentId,
    Guid? OrderItemId,
    string AdjustmentType,
    decimal Amount,
    string Reason,
    Guid CreatedByUserId,
    DateTimeOffset CreatedAt);

public sealed record OrderResponse(
    Guid OrderId,
    string OrderNumber,
    Guid CustomerId,
    string CustomerName,
    string Status,
    bool IsBulkOrder,
    string FulfillmentType,
    DateOnly? ExpectedFulfillmentDate,
    string? PlaceOfSupplyState,
    JsonElement? DeliveryAddress,
    decimal Subtotal,
    decimal DiscountAmount,
    decimal TaxableAmount,
    decimal CgstAmount,
    decimal SgstAmount,
    decimal IgstAmount,
    decimal TaxAmount,
    decimal GrandTotal,
    string PaymentStatus,
    Guid CreatedByUserId,
    Guid? ConfirmedByUserId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ConfirmedAt,
    DateTimeOffset? PricesLockedAt,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? CancelledAt,
    string? CancellationReason,
    Guid? RemainingClosedByUserId,
    DateTimeOffset? RemainingClosedAt,
    string? RemainingCloseReason,
    IReadOnlyList<OrderItemResponse> Items,
    IReadOnlyList<OrderNoteResponse> Notes,
    IReadOnlyList<OrderPriceAdjustmentResponse> PriceAdjustments,
    IReadOnlyList<OrderStatusHistoryResponse> StatusHistory);

public sealed record OrderListItemResponse(
    Guid OrderId,
    string OrderNumber,
    Guid CustomerId,
    string CustomerName,
    string Status,
    bool IsBulkOrder,
    string FulfillmentType,
    DateOnly? ExpectedFulfillmentDate,
    decimal GrandTotal,
    string PaymentStatus,
    DateTimeOffset CreatedAt);

public sealed record OrderStatusTransitionResponse(
    string CurrentStatus,
    IReadOnlyList<string> AllowedNextStatuses);

public sealed record OrderListResponse(
    IReadOnlyList<OrderListItemResponse> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages)
{
    public static OrderListResponse From(PagedResult<OrderListItemResponse> page) =>
        new(page.Items, page.Page, page.PageSize, page.TotalCount, page.TotalPages);
}
