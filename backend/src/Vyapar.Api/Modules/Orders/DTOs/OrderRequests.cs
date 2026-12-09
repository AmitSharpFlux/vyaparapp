using System.ComponentModel.DataAnnotations;
using Vyapar.Api.Modules.Customers.DTOs;

namespace Vyapar.Api.Modules.Orders.DTOs;

public sealed class CreateOrderRequest
{
    public Guid? CustomerId { get; init; }
    public CreateCustomerRequest? NewCustomer { get; init; }
    public DateOnly? ExpectedFulfillmentDate { get; init; }
    [Required, RegularExpression("^(delivery|collection)$")]
    public string FulfillmentType { get; init; } = "collection";
    [MaxLength(100)] public string? PlaceOfSupplyState { get; init; }
    public OrderDeliveryAddressRequest? DeliveryAddress { get; init; }
    [Required, MinLength(1), MaxLength(100)]
    public IReadOnlyList<OrderItemRequest> Items { get; init; } = [];
    [MaxLength(2000)] public string? Note { get; init; }
    /// <summary>
    /// Set by clients that save drafts offline: retrying a create with the same id returns the order already
    /// created instead of creating a second one.
    /// </summary>
    public Guid? ClientDraftId { get; init; }
}

public sealed class UpdateDraftOrderRequest
{
    public Guid? CustomerId { get; init; }
    public DateOnly? ExpectedFulfillmentDate { get; init; }
    [Required, RegularExpression("^(delivery|collection)$")]
    public string FulfillmentType { get; init; } = "collection";
    [MaxLength(100)] public string? PlaceOfSupplyState { get; init; }
    public OrderDeliveryAddressRequest? DeliveryAddress { get; init; }
    [Required, MinLength(1), MaxLength(100)]
    public IReadOnlyList<OrderItemRequest> Items { get; init; } = [];
    [MaxLength(2000)] public string? Note { get; init; }
    /// <summary>
    /// Optional optimistic-concurrency check: the order's <c>UpdatedAt</c> as the client last saw it. When the order
    /// has changed since, the update is refused with 409 <c>order_changed</c> so newer server data is never overwritten.
    /// </summary>
    public DateTimeOffset? ExpectedUpdatedAt { get; init; }
}

public sealed class OrderItemRequest
{
    [Required] public Guid ProductSkuId { get; init; }
    [Range(typeof(decimal), "0.0001", "999999999999")]
    public decimal Quantity { get; init; }
    [Range(typeof(decimal), "0", "100")]
    public decimal? DiscountPercent { get; init; }
    [Range(typeof(decimal), "0", "999999999999")]
    public decimal? OverrideUnitPrice { get; init; }
    [MaxLength(500)] public string? AdjustmentReason { get; init; }
}

public sealed class OrderDeliveryAddressRequest
{
    [Required, MaxLength(250)] public string AddressLine1 { get; init; } = string.Empty;
    [MaxLength(250)] public string? AddressLine2 { get; init; }
    [Required, MaxLength(100)] public string City { get; init; } = string.Empty;
    [Required, MaxLength(100)] public string State { get; init; } = string.Empty;
    [Required, MaxLength(10)] public string PinCode { get; init; } = string.Empty;
    [MaxLength(200)] public string? ContactName { get; init; }
    [MaxLength(20)] public string? ContactPhone { get; init; }
}

public sealed class OrderStatusRequest
{
    [MaxLength(1000)] public string? Remark { get; init; }
}

public sealed class CancelOrderRequest
{
    [Required, MaxLength(1000)] public string Reason { get; init; } = string.Empty;
}

public sealed class OrderListRequest
{
    [MaxLength(40)] public string? OrderNumber { get; init; }
    [MaxLength(200)] public string? Customer { get; init; }
    [RegularExpression("^(draft|pending_confirmation|confirmed|processing|ready_for_collection|completed|cancelled)$")]
    public string? Status { get; init; }
    [RegularExpression("^(unpaid|partially_paid|paid|refunded)$")]
    public string? PaymentStatus { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    [Range(1, 100000)] public int Page { get; init; } = 1;
    [Range(1, 100)] public int PageSize { get; init; } = 20;
    public bool? IsBulkOrder { get; init; }
}
