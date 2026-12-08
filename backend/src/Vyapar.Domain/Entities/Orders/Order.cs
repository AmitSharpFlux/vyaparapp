using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Orders;

public sealed class Order : ITenantOwnedEntity
{
    public Guid OrderId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid CustomerId { get; set; }
    public required string OrderNumber { get; set; }
    public string Status { get; set; } = OrderStatusCodes.Draft;
    public bool IsBulkOrder { get; set; }
    public required string FulfillmentType { get; set; }
    public DateOnly? ExpectedFulfillmentDate { get; set; }
    public string? DeliveryAddressSnapshot { get; set; }
    public string? PlaceOfSupplyState { get; set; }
    public decimal Subtotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TaxableAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal GrandTotal { get; set; }
    public string PaymentStatus { get; set; } = "unpaid";
    public Guid CreatedByUserId { get; set; }
    public Guid? ConfirmedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ConfirmedAt { get; set; }
    public DateTimeOffset? PricesLockedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public string? CancellationReason { get; set; }
    public Guid? RemainingClosedByUserId { get; set; }
    public DateTimeOffset? RemainingClosedAt { get; set; }
    public string? RemainingCloseReason { get; set; }

    public ICollection<OrderItem> Items { get; } = [];
    public ICollection<OrderStatusHistory> StatusHistory { get; } = [];
    public ICollection<OrderNote> Notes { get; } = [];
    public ICollection<OrderPriceAdjustment> PriceAdjustments { get; } = [];
    public ICollection<OrderFulfillment> Fulfillments { get; } = [];
    public ICollection<BulkOrderAmendment> BulkAmendments { get; } = [];
}
