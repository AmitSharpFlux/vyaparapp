using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Orders;

public sealed class BulkOrderAmendmentItem : ITenantOwnedEntity
{
    public Guid BulkOrderAmendmentItemId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid OrderId { get; set; }
    public Guid BulkOrderAmendmentId { get; set; }
    public Guid OrderItemId { get; set; }
    public decimal PreviousQuantity { get; set; }
    public decimal? RequestedQuantity { get; set; }
    public decimal PreviousUnitPrice { get; set; }
    public decimal? RequestedUnitPrice { get; set; }
    public string PreviousSnapshotJson { get; set; } = "{}";
    public string? ApprovedSnapshotJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public BulkOrderAmendment Amendment { get; set; } = null!;
    public OrderItem OrderItem { get; set; } = null!;
}
