using Vyapar.Api.Modules.Pricing;

namespace Vyapar.Api.Modules.Pricing.DTOs;

public static class ResolvedPriceStatuses
{
    public const string Priced = "priced";
    public const string Conflict = "conflict";
    public const string InvalidRule = "invalid_rule";
    public const string MissingPrice = "missing_price";
    public const string NoPriceList = "no_price_list";
    public const string PriceListNotApplicable = "price_list_not_applicable";
    public const string SkuNotFound = "sku_not_found";
    public const string SkuInactive = "sku_inactive";
    public const string CustomerNotFound = "customer_not_found";
    public const string InvalidQuantity = "invalid_quantity";
}

/// <summary>
/// The final price of one line, how it was chosen, and the standard price it differs from. When
/// <see cref="Status"/> is not <c>priced</c>, <see cref="SellingPrice"/> is null: no price is ever guessed.
/// </summary>
/// <param name="BasePrice">The standard price-list price (customer's assigned list or default/selected list).</param>
/// <param name="DiscountAmount">BasePrice − SellingPrice per unit, when both are known in the same currency.</param>
/// <param name="LineAmount">SellingPrice × Quantity, rounded to 2 decimals.</param>
/// <param name="PricingSource">TRANSACTION_OVERRIDE, CUSTOMER_SPECIFIC, CUSTOMER_TYPE, CUSTOMER_PRICE_LIST, SELECTED_PRICE_LIST or SHOP_DEFAULT_PRICE_LIST.</param>
/// <param name="Explanation">The steps that led to the price, in order.</param>
public sealed record ResolvedPriceResponse(
    string Status,
    Guid ProductSkuId,
    string? SkuCode,
    Guid? CustomerId,
    Guid? CustomerTypeId,
    decimal? Quantity,
    DateOnly PricingDate,
    decimal? SellingPrice,
    decimal? BasePrice,
    decimal? DiscountAmount,
    decimal? DiscountPercent,
    decimal? LineAmount,
    string? CurrencyCode,
    string? PricingSource,
    AppliedPricingRule? AppliedRule,
    Guid? PriceListId,
    string? PriceListCode,
    Guid? PriceListItemId,
    string? BasePriceSource,
    IReadOnlyList<PricingConflict> Conflicts,
    OverrideAudit? Override,
    IReadOnlyList<string> Explanation,
    string Message,
    DateTimeOffset ResolvedAt)
{
    /// <summary>Minimum quantity of the price-list row used, if any.</summary>
    public decimal? ListMinQuantity { get; init; }

    /// <summary>Validity of the price-list row used.</summary>
    public DateOnly? ListEffectiveFrom { get; init; }

    public DateOnly? ListEffectiveTo { get; init; }
}
