using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Shops;

public sealed class Shop : ITenantOwnedEntity
{
    public Guid ShopId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public required string ShopName { get; set; }
    public string? LegalBusinessName { get; set; }
    public string? ShopCode { get; set; }

    /// <summary>Business type code; see <see cref="ShopReferenceData.BusinessTypes"/>.</summary>
    public string? ShopType { get; set; }

    public string? OwnerName { get; set; }
    public string? PhoneNumber { get; set; }
    public string? Email { get; set; }

    /// <summary>GSTIN. Optional because not every shop is GST-registered. Also exposed as the default business GSTIN in tax settings.</summary>
    public string? GstNumber { get; set; }

    public string? PanNumber { get; set; }
    public string? Address { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    public string? Pincode { get; set; }
    public string? Country { get; set; }

    /// <summary>Storage key of the logo file. The binary lives in file storage, never in the database.</summary>
    public string? LogoStorageKey { get; set; }

    public string? Description { get; set; }
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Tenant Tenant { get; set; } = null!;
    public ShopSetting? Setting { get; set; }
    public ICollection<Vyapar.Domain.Entities.Gst.GstTaxRate> GstTaxRates { get; } = [];
}
