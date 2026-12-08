using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Orders;

public sealed class OrderStatusHistory : ITenantOwnedEntity
{
    public Guid OrderStatusHistoryId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid OrderId { get; set; }
    public string? PreviousStatus { get; set; }
    public required string NewStatus { get; set; }
    public Guid ChangedByUserId { get; set; }
    public string? Remark { get; set; }
    public DateTimeOffset ChangedAt { get; set; } = DateTimeOffset.UtcNow;
}
