using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Customers;

/// <summary>A customer of the business. Tenant-scoped; linked to one or more shops through <see cref="CustomerShopMapping"/>.</summary>
public sealed class Customer : ITenantOwnedEntity
{
    public Guid CustomerId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }

    /// <summary>Generated per tenant, e.g. CUS-000042. Unique within the tenant.</summary>
    public required string CustomerCode { get; set; }

    public required string CustomerName { get; set; }

    /// <summary>Lower-case, single-spaced name used for search and duplicate detection.</summary>
    public required string NormalizedName { get; set; }

    /// <summary>E.164, e.g. +919876543210.</summary>
    public required string MobileNumber { get; set; }

    public string? AlternateMobileNumber { get; set; }
    public string? WhatsAppNumber { get; set; }
    public string? Email { get; set; }
    public Guid CustomerTypeId { get; set; }
    public string? CompanyName { get; set; }
    public string? Gstin { get; set; }
    public string? PanNumber { get; set; }

    // Billing address (structured). Delivery addresses live in customer_addresses.
    public required string BillingAddressLine1 { get; set; }
    public string? BillingAddressLine2 { get; set; }
    public required string City { get; set; }
    public required string State { get; set; }
    public required string Country { get; set; }
    public required string PinCode { get; set; }

    public string? Notes { get; set; }
    public bool IsActive { get; set; } = true;
    public Guid? CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public CustomerType CustomerType { get; set; } = null!;
    public ICollection<CustomerAddress> Addresses { get; } = [];
    public ICollection<CustomerShopMapping> ShopMappings { get; } = [];
    public CustomerCreditSetting? CreditSetting { get; set; }
}
