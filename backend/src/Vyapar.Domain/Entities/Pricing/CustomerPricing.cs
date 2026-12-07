using Vyapar.Domain.Entities.Customers;
using Vyapar.Domain.Entities.Products;
using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Pricing;

/// <summary>Where a resolved price came from, highest priority first.</summary>
public static class PricingSourceCodes
{
    public const string TransactionOverride = "TRANSACTION_OVERRIDE";
    public const string CustomerSpecific = "CUSTOMER_SPECIFIC";
    public const string CustomerType = "CUSTOMER_TYPE";
    public const string CustomerPriceList = "CUSTOMER_PRICE_LIST";

    /// <summary>A price list chosen explicitly by the caller (replaces levels 4 and 5).</summary>
    public const string SelectedPriceList = "SELECTED_PRICE_LIST";

    public const string ShopDefaultPriceList = "SHOP_DEFAULT_PRICE_LIST";
}

/// <summary>
/// A special price for one customer, SKU and shop, optionally limited to a quantity range. It never changes the
/// standard price list. Active rules of a customer and SKU may not overlap in dates and quantities (exclusion
/// constraint), so at most one applies to any order line.
/// </summary>
public sealed class CustomerSkuPrice : ITenantOwnedEntity
{
    public Guid CustomerSkuPriceId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid CustomerId { get; set; }
    public Guid ProductSkuId { get; set; }
    public decimal SellingPrice { get; set; }
    public required string CurrencyCode { get; set; }

    /// <summary>Applies from this quantity (in selling units); null = any.</summary>
    public decimal? MinQuantity { get; set; }

    /// <summary>Applies up to and including this quantity; null = no upper limit.</summary>
    public decimal? MaxQuantity { get; set; }

    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public required string Reason { get; set; }
    public bool IsActive { get; set; } = true;
    public Guid? CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Customer Customer { get; set; } = null!;
    public ProductSku Sku { get; set; } = null!;
}

public static class CustomerTypeRuleTypes
{
    /// <summary>A set price for the SKU.</summary>
    public const string FixedPrice = "fixed_price";

    /// <summary>A percentage off the customer's base price (assigned or default price list).</summary>
    public const string PercentageDiscount = "percentage_discount";

    /// <summary>An amount off the customer's base price, in the rule's currency.</summary>
    public const string AmountDiscount = "amount_discount";

    public static readonly IReadOnlyList<string> All = [FixedPrice, PercentageDiscount, AmountDiscount];
}

/// <summary>
/// A pricing rule for all customers of a type (wholesale, distributor…) for one SKU in one shop. Overlapping rules
/// (dates and quantities) must have different <see cref="Priority"/> values; the lowest number wins.
/// </summary>
public sealed class CustomerTypeSkuPrice : ITenantOwnedEntity
{
    public Guid CustomerTypeSkuPriceId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid CustomerTypeId { get; set; }
    public Guid ProductSkuId { get; set; }

    /// <summary><see cref="CustomerTypeRuleTypes"/>.</summary>
    public required string RuleType { get; set; }

    public decimal? FixedPrice { get; set; }
    public decimal? DiscountPercent { get; set; }
    public decimal? DiscountAmount { get; set; }
    public required string CurrencyCode { get; set; }
    public decimal? MinQuantity { get; set; }
    public decimal? MaxQuantity { get; set; }

    /// <summary>1 = strongest. Decides between overlapping rules of the same type and SKU.</summary>
    public int Priority { get; set; } = 100;

    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public required string Description { get; set; }
    public bool IsActive { get; set; } = true;
    public Guid? CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public CustomerType CustomerType { get; set; } = null!;
    public ProductSku Sku { get; set; } = null!;
}

/// <summary>
/// The price list a customer buys from in a shop, for a date range (one active assignment per customer, shop and
/// date). Without one, the shop's default price list applies.
/// </summary>
public sealed class CustomerPriceListAssignment : ITenantOwnedEntity
{
    public Guid CustomerPriceListAssignmentId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid CustomerId { get; set; }
    public Guid PriceListId { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public bool IsActive { get; set; } = true;
    public string? Reason { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public PriceList PriceList { get; set; } = null!;

    public bool IsEffectiveOn(DateOnly date) => IsActive && EffectiveFrom <= date && (EffectiveTo is null || EffectiveTo >= date);
}

public static class CustomerPricingRuleKinds
{
    public const string CustomerSkuPrice = "customer_sku_price";
    public const string CustomerTypePrice = "customer_type_price";
    public const string PriceListAssignment = "price_list_assignment";
}

public static class CustomerPricingActions
{
    public const string Created = "created";
    public const string Updated = "updated";
    public const string Deactivated = "deactivated";
    public const string Reactivated = "reactivated";

    /// <summary>An assignment ended because a new one was made, or was removed.</summary>
    public const string Ended = "ended";
}

/// <summary>
/// Append-only audit of customer-specific, customer-type and price-list-assignment changes, with before/after
/// snapshots. Database triggers and row-level security prevent updates and deletes.
/// </summary>
public sealed class CustomerPricingHistory : ITenantOwnedEntity
{
    public Guid CustomerPricingHistoryId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }

    /// <summary><see cref="CustomerPricingRuleKinds"/>.</summary>
    public required string RuleKind { get; set; }

    public Guid RuleId { get; set; }

    /// <summary><see cref="CustomerPricingActions"/>.</summary>
    public required string Action { get; set; }

    public Guid? CustomerId { get; set; }
    public Guid? CustomerTypeId { get; set; }
    public Guid? ProductSkuId { get; set; }
    public Guid? PriceListId { get; set; }
    public decimal? PreviousPrice { get; set; }
    public decimal? NewPrice { get; set; }

    /// <summary>JSON snapshot of the rule before the change (null when created).</summary>
    public string? PreviousValues { get; set; }

    /// <summary>JSON snapshot of the rule after the change.</summary>
    public string? NewValues { get; set; }

    public required string Reason { get; set; }
    public Guid? ChangedByUserId { get; set; }
    public DateTimeOffset ChangedAt { get; set; } = DateTimeOffset.UtcNow;
}
