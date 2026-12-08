using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Orders;

public sealed class OrderNumberSequence : ITenantOwnedEntity
{
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public long LastValue { get; set; }
}
