using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Orders;

public sealed class OrderFulfillmentItem : ITenantOwnedEntity
{
    public Guid OrderFulfillmentItemId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid OrderId { get; set; }
    public Guid OrderFulfillmentId { get; set; }
    public Guid OrderItemId { get; set; }
    public decimal PlannedQuantity { get; set; }
    public decimal FulfilledQuantity { get; set; }
    public decimal UnitPrice { get; set; }
    public string? PriceSnapshotJson { get; set; }
    public string? TaxSnapshotJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public OrderFulfillment Fulfillment { get; set; } = null!;
    public OrderItem OrderItem { get; set; } = null!;
}
