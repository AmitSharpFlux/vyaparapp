using Vyapar.Domain.Entities.Pricing;
using Vyapar.Domain.Entities.Products;

namespace Vyapar.Application.Pricing;

/// <summary>Currency and calendar of a shop, for pricing dates and defaults.</summary>
public sealed record ShopPricingSettings(Guid ShopId, bool IsActive, string? CurrencyCode, string? TimeZone);

public enum PriceFilter
{
    All,
    Priced,
    Unpriced,
}

/// <param name="CategoryIds">SKUs of products in any of these categories; null for all.</param>
public sealed record SkuPriceSearchCriteria(
    Guid PriceListId,
    DateOnly AsOf,
    string? Term,
    IReadOnlyCollection<Guid>? CategoryIds,
    Guid? ProductId,
    PriceFilter Filter,
    bool IncludeInactiveSkus,
    int Page,
    int PageSize);

/// <param name="ProductSkuIds">Explicit SKUs; when set, the other filters are ignored.</param>
public sealed record SkuScope(IReadOnlyCollection<Guid>? CategoryIds, Guid? ProductId, IReadOnlyCollection<Guid>? ProductSkuIds);

/// <summary>Price lists, prices and append-only price history of the current business.</summary>
public interface IPricingRepository
{
    Task<ShopPricingSettings?> GetShopSettingsAsync(Guid shopId, CancellationToken cancellationToken);

    Task<List<PriceList>> ListPriceListsAsync(Guid shopId, CancellationToken cancellationToken);

    /// <summary>Tracked price list.</summary>
    Task<PriceList?> GetPriceListAsync(Guid priceListId, CancellationToken cancellationToken);

    /// <summary>
    /// Locks the price list row until the request transaction ends, so concurrent price changes to one list are
    /// applied one after another and each history row records the true previous price.
    /// </summary>
    Task LockPriceListAsync(Guid priceListId, CancellationToken cancellationToken);

    Task<bool> PriceListCodeExistsAsync(Guid shopId, string code, Guid? excludePriceListId, CancellationToken cancellationToken);

    /// <summary>Active default lists of the shop whose dates overlap the given range.</summary>
    Task<List<PriceList>> FindOverlappingDefaultsAsync(Guid shopId, DateOnly rangeStart, DateOnly? rangeEnd, Guid? excludePriceListId, CancellationToken cancellationToken);

    /// <summary>The shop's active default list in effect on the date, if any.</summary>
    Task<PriceList?> FindDefaultPriceListAsync(Guid shopId, DateOnly asOf, CancellationToken cancellationToken);

    /// <summary>Number of SKUs priced on the date, per list.</summary>
    Task<Dictionary<Guid, int>> CountPricedSkusAsync(IReadOnlyCollection<Guid> priceListIds, DateOnly asOf, CancellationToken cancellationToken);

    /// <summary>Tracked active price rows (current and future) of a list, optionally for some SKUs only.</summary>
    Task<List<PriceListItem>> ListActiveItemsAsync(Guid priceListId, IReadOnlyCollection<Guid>? productSkuIds, CancellationToken cancellationToken);

    /// <summary>The active price row of the SKU in the list effective on the date.</summary>
    Task<PriceListItem?> FindEffectiveItemAsync(Guid priceListId, Guid productSkuId, DateOnly asOf, CancellationToken cancellationToken);

    /// <summary>A page of SKUs with their current and future prices in the list.</summary>
    Task<(List<ProductSku> Skus, List<PriceListItem> Items, int TotalCount)> SearchSkuPricesAsync(SkuPriceSearchCriteria criteria, CancellationToken cancellationToken);

    /// <summary>SKUs with product, variant and packaging details.</summary>
    Task<List<ProductSku>> GetSkusAsync(IReadOnlyCollection<Guid> productSkuIds, CancellationToken cancellationToken);

    /// <summary>SKUs by code (upper-case) with details.</summary>
    Task<List<ProductSku>> FindSkusByCodesAsync(IReadOnlyCollection<string> skuCodes, CancellationToken cancellationToken);

    /// <summary>Ids of SKUs in the scope.</summary>
    Task<List<Guid>> ListSkuIdsAsync(SkuScope scope, CancellationToken cancellationToken);

    /// <summary>History rows of the given lists (newest first), optionally for one SKU.</summary>
    Task<(List<SkuPriceHistory> Items, int TotalCount)> SearchHistoryAsync(Guid? productSkuId, IReadOnlyCollection<Guid> priceListIds, int page, int pageSize, CancellationToken cancellationToken);

    /// <summary>Display names of users who are members of the current business (others are omitted).</summary>
    Task<Dictionary<Guid, string>> GetMemberNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);

    void AddPriceList(PriceList priceList);
    void AddItem(PriceListItem item);
    void AddHistory(SkuPriceHistory history);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
