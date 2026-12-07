namespace Vyapar.Api.Modules.Pricing.DTOs;

/// <param name="IsEffectiveToday">Active and within its dates today (shop time zone).</param>
/// <param name="PricedSkuCount">SKUs with a price today.</param>
public sealed record PriceListResponse(
    Guid PriceListId,
    Guid ShopId,
    string PriceListCode,
    string PriceListName,
    string? Description,
    string PriceListType,
    string CurrencyCode,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    bool IsDefault,
    bool IsActive,
    bool IsEffectiveToday,
    int PricedSkuCount,
    Guid? CreatedByUserId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <param name="ReplacedDefaults">Codes of lists that stopped being default.</param>
public sealed record SetDefaultPriceListResponse(PriceListResponse PriceList, IReadOnlyList<string> ReplacedDefaults);

public sealed record CopyPriceListResponse(PriceListResponse PriceList, int CopiedPriceCount);

public sealed record SkuSummary(Guid ProductSkuId, string SkuCode, string ProductName, string? VariantName, string PackagingName, string SellingUnitSymbol, bool IsActive);

public sealed record PriceListItemResponse(Guid PriceListItemId, decimal SellingPrice, decimal? MinSellingQuantity, DateOnly EffectiveFrom, DateOnly? EffectiveTo);

/// <param name="CurrentPrice">Price in effect on <see cref="SkuPricesPage.AsOf"/>; null when the SKU has no price.</param>
/// <param name="ScheduledPrices">Future prices already set.</param>
public sealed record SkuPriceRow(SkuSummary Sku, PriceListItemResponse? CurrentPrice, IReadOnlyList<PriceListItemResponse> ScheduledPrices);

public sealed record SkuPricesPage(Guid PriceListId, string CurrencyCode, DateOnly AsOf, IReadOnlyList<SkuPriceRow> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}

/// <param name="Changed">False when the requested price equals the current one (nothing recorded).</param>
public sealed record SkuPriceChangeResponse(bool Changed, SkuPriceRow Price);
