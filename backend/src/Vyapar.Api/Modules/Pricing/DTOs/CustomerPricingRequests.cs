using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Pricing.DTOs;

public sealed class CreateCustomerPriceRequest
{
    public Guid ProductSkuId { get; init; }
    public decimal SellingPrice { get; init; }
    public decimal? MinQuantity { get; init; }
    public decimal? MaxQuantity { get; init; }

    /// <summary>Today (shop time zone) or later; default today.</summary>
    public DateOnly? EffectiveFrom { get; init; }

    public DateOnly? EffectiveTo { get; init; }
    [Required, MaxLength(500)] public string Reason { get; init; } = string.Empty;
}

/// <summary>The customer and SKU are fixed; a reason for the change is required.</summary>
public sealed class UpdateCustomerPriceRequest
{
    public decimal SellingPrice { get; init; }
    public decimal? MinQuantity { get; init; }
    public decimal? MaxQuantity { get; init; }
    public DateOnly EffectiveFrom { get; init; }
    public DateOnly? EffectiveTo { get; init; }
    [Required, MaxLength(500)] public string Reason { get; init; } = string.Empty;
}

public sealed class CreateCustomerTypePriceRequest
{
    public Guid CustomerTypeId { get; init; }
    public Guid ProductSkuId { get; init; }

    /// <summary><c>fixed_price</c>, <c>percentage_discount</c> or <c>amount_discount</c>.</summary>
    [Required] public string RuleType { get; init; } = "fixed_price";

    /// <summary>The price, the percentage (0–100, exclusive) or the amount, depending on <see cref="RuleType"/>.</summary>
    public decimal Value { get; init; }

    public decimal? MinQuantity { get; init; }
    public decimal? MaxQuantity { get; init; }

    /// <summary>1 = strongest; overlapping rules need different priorities (default 100).</summary>
    public int? Priority { get; init; }

    public DateOnly? EffectiveFrom { get; init; }
    public DateOnly? EffectiveTo { get; init; }
    [Required, MaxLength(500)] public string Description { get; init; } = string.Empty;
}

/// <summary>Customer type and SKU are fixed.</summary>
public sealed class UpdateCustomerTypePriceRequest
{
    [Required] public string RuleType { get; init; } = "fixed_price";
    public decimal Value { get; init; }
    public decimal? MinQuantity { get; init; }
    public decimal? MaxQuantity { get; init; }
    public int? Priority { get; init; }
    public DateOnly EffectiveFrom { get; init; }
    public DateOnly? EffectiveTo { get; init; }
    [Required, MaxLength(500)] public string Description { get; init; } = string.Empty;

    /// <summary>Why the rule changes (recorded in history).</summary>
    [Required, MaxLength(500)] public string Reason { get; init; } = string.Empty;
}

public sealed class SetRuleActivationRequest
{
    public bool IsActive { get; init; }
    [Required, MaxLength(500)] public string Reason { get; init; } = string.Empty;
}

/// <summary>Assigns (or changes) the customer's price list from a date; the current assignment ends the day before.</summary>
public sealed class AssignCustomerPriceListRequest
{
    public Guid PriceListId { get; init; }
    public DateOnly? EffectiveFrom { get; init; }
    public DateOnly? EffectiveTo { get; init; }
    [MaxLength(500)] public string? Reason { get; init; }
}

public sealed class RemoveCustomerPriceListRequest
{
    public DateOnly? EffectiveFrom { get; init; }
    [Required, MaxLength(500)] public string Reason { get; init; } = string.Empty;
}

public sealed class CustomerTypePriceQuery
{
    public Guid? CustomerTypeId { get; init; }
    public Guid? ProductSkuId { get; init; }
    public bool IncludeInactive { get; init; }
}

public sealed class CustomerPricingHistoryQuery
{
    public Guid? CustomerId { get; init; }
    public Guid? CustomerTypeId { get; init; }
    public Guid? ProductSkuId { get; init; }
    [Range(1, int.MaxValue)] public int Page { get; init; } = 1;
    [Range(1, 200)] public int PageSize { get; init; } = 50;
}
