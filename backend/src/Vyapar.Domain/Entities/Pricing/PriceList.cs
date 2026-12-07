using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Pricing;

/// <summary>Kinds of price list. Customer and customer-type pricing (Prompt 10) maps onto these.</summary>
public static class PriceListTypes
{
    public const string Retail = "retail";
    public const string Wholesale = "wholesale";
    public const string Distributor = "distributor";
    public const string Special = "special";

    public static readonly IReadOnlyList<string> All = [Retail, Wholesale, Distributor, Special];
}

/// <summary>
/// A set of SKU prices for one shop (retail, wholesale…), valid between effective dates. At most one active
/// default list may be in effect for a shop on any date (database exclusion constraint).
/// </summary>
public sealed class PriceList : ITenantOwnedEntity
{
    public Guid PriceListId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }

    /// <summary>Upper-case code, unique within the shop.</summary>
    public required string PriceListCode { get; set; }

    public required string PriceListName { get; set; }
    public string? Description { get; set; }

    /// <summary>ISO 4217 code, e.g. INR.</summary>
    public required string CurrencyCode { get; set; }

    /// <summary><see cref="PriceListTypes"/>.</summary>
    public required string PriceListType { get; set; }

    /// <summary>First day the list applies (shop calendar date).</summary>
    public DateOnly EffectiveFrom { get; set; }

    /// <summary>Last day the list applies (inclusive); null for open-ended.</summary>
    public DateOnly? EffectiveTo { get; set; }

    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;
    public Guid? CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public bool IsEffectiveOn(DateOnly date) => EffectiveFrom <= date && (EffectiveTo is null || EffectiveTo >= date);
}
