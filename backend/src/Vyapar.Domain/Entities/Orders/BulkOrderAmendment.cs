using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Orders;

public sealed class BulkOrderAmendment : ITenantOwnedEntity
{
    public Guid BulkOrderAmendmentId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid OrderId { get; set; }
    public string Status { get; set; } = BulkOrderAmendmentStatuses.Requested;
    public required string Reason { get; set; }
    public Guid RequestedByUserId { get; set; }
    public DateTimeOffset RequestedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? ReviewedByUserId { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? ReviewRemark { get; set; }

    public Order Order { get; set; } = null!;
    public ICollection<BulkOrderAmendmentItem> Items { get; } = [];
}
