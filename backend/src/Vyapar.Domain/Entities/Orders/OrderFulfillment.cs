using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Orders;

public sealed class OrderFulfillment : ITenantOwnedEntity
{
    public Guid OrderFulfillmentId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid OrderId { get; set; }
    public int FulfillmentNumber { get; set; }
    public DateOnly? ScheduledDate { get; set; }
    public DateOnly? FulfilledDate { get; set; }
    public required string FulfillmentType { get; set; }
    public string Status { get; set; } = OrderFulfillmentStatuses.Pending;
    public Guid CreatedByUserId { get; set; }
    public Guid? HandledByUserId { get; set; }
    public Guid? CancelledByUserId { get; set; }
    public string? Notes { get; set; }
    public string? CancellationReason { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CancelledAt { get; set; }

    public Order Order { get; set; } = null!;
    public ICollection<OrderFulfillmentItem> Items { get; } = [];
}
