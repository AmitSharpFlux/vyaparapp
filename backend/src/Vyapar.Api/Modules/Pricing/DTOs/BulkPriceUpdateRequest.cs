using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Pricing.DTOs;

public static class BulkPriceModes
{
    /// <summary>Change existing prices by a percentage (e.g. 5 or -10).</summary>
    public const string Percentage = "percentage";

    /// <summary>Change existing prices by an amount (e.g. -2 for ₹2 less).</summary>
    public const string FixedAmount = "fixed_amount";

    /// <summary>Set given prices for given SKUs (bulk editing).</summary>
    public const string SetPrices = "set";

    public static readonly IReadOnlyList<string> All = [Percentage, FixedAmount, SetPrices];
}

public sealed class BulkPriceItem
{
    public Guid ProductSkuId { get; init; }
    public decimal SellingPrice { get; init; }
    public decimal? MinSellingQuantity { get; init; }
}

/// <summary>
/// A bulk change to one price list. Preview it first; apply it with the preview's token, which fails (409) if
/// prices changed in between. Percentage and amount changes only affect SKUs that already have a price.
/// </summary>
public sealed class BulkPriceUpdateRequest
{
    /// <summary><c>percentage</c>, <c>fixed_amount</c> or <c>set</c>.</summary>
    [Required] public string Mode { get; init; } = BulkPriceModes.Percentage;

    /// <summary>Percentage or amount for the adjusting modes.</summary>
    public decimal? Value { get; init; }

    /// <summary>Round new prices to this step (0.01 by default; 0.05, 0.10, 0.50, 1, 5 or 10).</summary>
    public decimal? RoundTo { get; init; }

    /// <summary>Scope for adjusting modes: a category (with subcategories), a product, or chosen SKUs. Empty: whole list.</summary>
    public Guid? CategoryId { get; init; }

    public Guid? ProductId { get; init; }
    public IReadOnlyList<Guid>? ProductSkuIds { get; init; }

    /// <summary>Prices for the <c>set</c> mode.</summary>
    public IReadOnlyList<BulkPriceItem>? Items { get; init; }

    public DateOnly? EffectiveFrom { get; init; }
    [Required, MaxLength(500)] public string Reason { get; init; } = string.Empty;

    /// <summary>Token from the preview; required to apply.</summary>
    public string? PreviewToken { get; init; }
}
