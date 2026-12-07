using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Customers;

/// <summary>Links a tenant customer to a shop that serves it. One customer can be shared by several shops of the same tenant.</summary>
public sealed class CustomerShopMapping : ITenantOwnedEntity
{
    public Guid CustomerShopMappingId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid CustomerId { get; set; }
    public Guid ShopId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Customer Customer { get; set; } = null!;
}

/// <summary>Per-tenant counter behind generated customer codes. Incremented atomically with INSERT … ON CONFLICT … RETURNING.</summary>
public sealed class CustomerCodeSequence : ITenantOwnedEntity
{
    public Guid TenantId { get; set; }
    public long LastValue { get; set; }
}
