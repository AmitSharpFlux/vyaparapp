using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Customers;

/// <summary>A delivery address. A customer may have several; at most one is the default.</summary>
public sealed class CustomerAddress : ITenantOwnedEntity
{
    public Guid CustomerAddressId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid CustomerId { get; set; }

    /// <summary>Short name such as "Home", "Warehouse" or "Branch 2".</summary>
    public string? Label { get; set; }

    public string? ContactName { get; set; }
    public string? ContactPhone { get; set; }
    public required string AddressLine1 { get; set; }
    public string? AddressLine2 { get; set; }
    public string? Landmark { get; set; }
    public required string City { get; set; }
    public required string State { get; set; }
    public required string Country { get; set; }
    public required string PinCode { get; set; }
    public bool IsDefault { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Customer Customer { get; set; } = null!;
}
