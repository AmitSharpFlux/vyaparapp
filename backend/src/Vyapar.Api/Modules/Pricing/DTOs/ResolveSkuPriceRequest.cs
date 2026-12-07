namespace Vyapar.Api.Modules.Pricing.DTOs;

/// <summary>Resolve the base selling price of SKUs in the active shop.</summary>
public sealed class ResolveSkuPriceRequest
{
    public Guid? ProductSkuId { get; init; }

    /// <summary>Several SKUs at once (up to 200); combined with <see cref="ProductSkuId"/> if both are given.</summary>
    public IReadOnlyList<Guid>? ProductSkuIds { get; init; }

    /// <summary>Use this list instead of the shop's default list.</summary>
    public Guid? PriceListId { get; init; }

    /// <summary>Date to price for (default today in the shop's time zone).</summary>
    public DateOnly? AsOfDate { get; init; }
}

public static class PriceResolutionStatuses
{
    public const string Priced = "priced";

    /// <summary>The applicable list has no active price for the SKU on the date.</summary>
    public const string MissingPrice = "missing_price";

    /// <summary>The shop has no active default list on the date (and none was selected).</summary>
    public const string NoPriceList = "no_price_list";

    /// <summary>The selected list is inactive, outside its dates, or belongs to another shop.</summary>
    public const string PriceListNotApplicable = "price_list_not_applicable";

    public const string SkuNotFound = "sku_not_found";
    public const string SkuInactive = "sku_inactive";
}

public static class PricingSources
{
    public const string DefaultPriceList = "default_price_list";
    public const string SelectedPriceList = "selected_price_list";
}

/// <summary>
/// The base selling price of a SKU, or the reason there is none. Never a guessed or zero price: when
/// <see cref="Status"/> is not <c>priced</c>, <see cref="SellingPrice"/> is null. Future orders store
/// <see cref="PriceListItemId"/>, <see cref="SellingPrice"/> and <see cref="ResolvedAt"/> as their locked price.
/// </summary>
public sealed record SkuPriceResolution(
    string Status,
    Guid ProductSkuId,
    string? SkuCode,
    Guid? PriceListId,
    string? PriceListCode,
    Guid? PriceListItemId,
    decimal? SellingPrice,
    string? CurrencyCode,
    decimal? MinSellingQuantity,
    DateOnly? EffectiveFrom,
    DateOnly? EffectiveTo,
    DateOnly AsOfDate,
    string? PricingSource,
    string Message,
    DateTimeOffset ResolvedAt);
