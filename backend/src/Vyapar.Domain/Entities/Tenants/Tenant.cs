using Vyapar.Domain.Entities.Shops;

namespace Vyapar.Domain.Entities.Tenants;

public sealed class Tenant
{
    public Guid TenantId { get; set; } = Guid.CreateVersion7();
    public required string TenantCode { get; set; }
    public required string BusinessName { get; set; }
    public string? LegalBusinessName { get; set; }
    public string? Email { get; set; }
    public string? MobileNumber { get; set; }
    public string? BusinessAddress { get; set; }
    public string? GstNumber { get; set; }
    public string? DefaultLanguage { get; set; }
    public string CurrencyCode { get; set; } = "INR";
    public string? Timezone { get; set; }
    public string TenantStatus { get; set; } = "active";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public ICollection<TenantUser> TenantUsers { get; } = [];
    public ICollection<Shop> Shops { get; } = [];
}

