using Microsoft.EntityFrameworkCore;
using Vyapar.Application.Pricing;
using Vyapar.Domain.Entities.Pricing;
using Vyapar.Domain.Entities.Products;
using Vyapar.Infrastructure.Persistence.Repositories.Products;

namespace Vyapar.Infrastructure.Persistence.Repositories.Pricing;

public sealed class PricingRepository(VyaparDbContext db) : IPricingRepository
{
    public Task<ShopPricingSettings?> GetShopSettingsAsync(Guid shopId, CancellationToken cancellationToken) =>
        db.Shops.Where(x => x.ShopId == shopId)
            .Select(x => new ShopPricingSettings(
                x.ShopId,
                x.IsActive,
                db.ShopSettings.Where(s => s.ShopId == x.ShopId).Select(s => s.CurrencyCode).FirstOrDefault(),
                db.ShopSettings.Where(s => s.ShopId == x.ShopId).Select(s => s.TimeZone).FirstOrDefault()))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<List<PriceList>> ListPriceListsAsync(Guid shopId, CancellationToken cancellationToken) =>
        db.PriceLists.Where(x => x.ShopId == shopId)
            .OrderByDescending(x => x.IsDefault).ThenBy(x => x.PriceListName)
            .AsNoTracking().ToListAsync(cancellationToken);

    public Task<PriceList?> GetPriceListAsync(Guid priceListId, CancellationToken cancellationToken) =>
        db.PriceLists.SingleOrDefaultAsync(x => x.PriceListId == priceListId, cancellationToken);

    public async Task LockPriceListAsync(Guid priceListId, CancellationToken cancellationToken) =>
        await db.Database.SqlQuery<int>($"SELECT 1 AS \"Value\" FROM price_lists WHERE price_list_id = {priceListId} FOR UPDATE").ToListAsync(cancellationToken);

    public Task<bool> PriceListCodeExistsAsync(Guid shopId, string code, Guid? excludePriceListId, CancellationToken cancellationToken) =>
        db.PriceLists.AnyAsync(x => x.ShopId == shopId && x.PriceListCode == code && x.PriceListId != excludePriceListId, cancellationToken);

    public Task<List<PriceList>> FindOverlappingDefaultsAsync(Guid shopId, DateOnly rangeStart, DateOnly? rangeEnd, Guid? excludePriceListId, CancellationToken cancellationToken) =>
        db.PriceLists
            .Where(x => x.ShopId == shopId && x.IsDefault && x.IsActive && x.PriceListId != excludePriceListId
                && (rangeEnd == null || x.EffectiveFrom <= rangeEnd)
                && (x.EffectiveTo == null || x.EffectiveTo >= rangeStart))
            .ToListAsync(cancellationToken);

    public Task<PriceList?> FindDefaultPriceListAsync(Guid shopId, DateOnly asOf, CancellationToken cancellationToken) =>
        db.PriceLists
            .Where(x => x.ShopId == shopId && x.IsDefault && x.IsActive && x.EffectiveFrom <= asOf && (x.EffectiveTo == null || x.EffectiveTo >= asOf))
            .AsNoTracking()
            .FirstOrDefaultAsync(cancellationToken);

    public Task<Dictionary<Guid, int>> CountPricedSkusAsync(IReadOnlyCollection<Guid> priceListIds, DateOnly asOf, CancellationToken cancellationToken) =>
        db.PriceListItems
            .Where(x => priceListIds.Contains(x.PriceListId) && x.IsActive && x.EffectiveFrom <= asOf && (x.EffectiveTo == null || x.EffectiveTo >= asOf))
            .GroupBy(x => x.PriceListId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

    public Task<List<PriceListItem>> ListActiveItemsAsync(Guid priceListId, IReadOnlyCollection<Guid>? productSkuIds, CancellationToken cancellationToken) =>
        db.PriceListItems
            .Where(x => x.PriceListId == priceListId && x.IsActive && (productSkuIds == null || productSkuIds.Contains(x.ProductSkuId)))
            .OrderBy(x => x.ProductSkuId).ThenBy(x => x.EffectiveFrom)
            .ToListAsync(cancellationToken);

    public Task<PriceListItem?> FindEffectiveItemAsync(Guid priceListId, Guid productSkuId, DateOnly asOf, CancellationToken cancellationToken) =>
        db.PriceListItems
            .Where(x => x.PriceListId == priceListId && x.ProductSkuId == productSkuId && x.IsActive && x.EffectiveFrom <= asOf && (x.EffectiveTo == null || x.EffectiveTo >= asOf))
            .AsNoTracking()
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<(List<ProductSku> Skus, List<PriceListItem> Items, int TotalCount)> SearchSkuPricesAsync(SkuPriceSearchCriteria criteria, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        var date = criteria.AsOf;
        var listId = criteria.PriceListId;
        var query = db.ProductSkus.AsQueryable();
        if (!criteria.IncludeInactiveSkus)
        {
            query = query.Where(x => x.IsActive);
        }

        if (criteria.ProductId is Guid productId)
        {
            query = query.Where(x => x.ProductId == productId);
        }

        if (criteria.CategoryIds is { } categories)
        {
            query = query.Where(x => categories.Contains(x.Product.ProductCategoryId));
        }

        if (!string.IsNullOrWhiteSpace(criteria.Term))
        {
            var term = criteria.Term.Trim();
            var like = "%" + EscapeLike(term) + "%";
            query = query.Where(x => EF.Functions.ILike(x.SkuCode, like, "\\")
                || EF.Functions.ILike(x.Product.NormalizedName, like, "\\")
                || (x.Variant != null && EF.Functions.ILike(x.Variant.NormalizedName, like, "\\"))
                || x.Barcode == term);
        }

        var priced = db.PriceListItems.Where(i => i.PriceListId == listId && i.IsActive && i.EffectiveFrom <= date && (i.EffectiveTo == null || i.EffectiveTo >= date));
        query = criteria.Filter switch
        {
            PriceFilter.Priced => query.Where(x => priced.Any(i => i.ProductSkuId == x.ProductSkuId)),
            PriceFilter.Unpriced => query.Where(x => !priced.Any(i => i.ProductSkuId == x.ProductSkuId)),
            _ => query,
        };

        var total = await query.CountAsync(cancellationToken);
        var skus = await WithDetails(query)
            .OrderBy(x => x.Product.NormalizedName)
            .ThenBy(x => x.Variant == null ? string.Empty : x.Variant.NormalizedName)
            .ThenBy(x => x.PackagingOption.BaseQuantity)
            .ThenBy(x => x.SkuCode)
            .Skip((criteria.Page - 1) * criteria.PageSize)
            .Take(criteria.PageSize)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        var ids = skus.Select(s => s.ProductSkuId).ToList();
        var items = await db.PriceListItems
            .Where(i => i.PriceListId == listId && ids.Contains(i.ProductSkuId) && i.IsActive && (i.EffectiveTo == null || i.EffectiveTo >= date))
            .OrderBy(i => i.EffectiveFrom)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        return (skus, items, total);
    }

    public Task<List<ProductSku>> GetSkusAsync(IReadOnlyCollection<Guid> productSkuIds, CancellationToken cancellationToken) =>
        WithDetails(db.ProductSkus.Where(x => productSkuIds.Contains(x.ProductSkuId))).AsNoTracking().ToListAsync(cancellationToken);

    public Task<List<ProductSku>> FindSkusByCodesAsync(IReadOnlyCollection<string> skuCodes, CancellationToken cancellationToken) =>
        WithDetails(db.ProductSkus.Where(x => skuCodes.Contains(x.SkuCode))).AsNoTracking().ToListAsync(cancellationToken);

    public Task<List<Guid>> ListSkuIdsAsync(SkuScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var query = db.ProductSkus.AsQueryable();
        if (scope.ProductSkuIds is { } ids)
        {
            query = query.Where(x => ids.Contains(x.ProductSkuId));
        }
        else
        {
            if (scope.ProductId is Guid productId)
            {
                query = query.Where(x => x.ProductId == productId);
            }

            if (scope.CategoryIds is { } categories)
            {
                query = query.Where(x => categories.Contains(x.Product.ProductCategoryId));
            }
        }

        return query.Select(x => x.ProductSkuId).ToListAsync(cancellationToken);
    }

    public async Task<(List<SkuPriceHistory> Items, int TotalCount)> SearchHistoryAsync(Guid? productSkuId, IReadOnlyCollection<Guid> priceListIds, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = db.SkuPriceHistory.Where(x => priceListIds.Contains(x.PriceListId));
        if (productSkuId is Guid skuId)
        {
            query = query.Where(x => x.ProductSkuId == skuId);
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(x => x.ChangedAt).ThenByDescending(x => x.SkuPriceHistoryId)
            .Skip((page - 1) * pageSize).Take(pageSize).AsNoTracking().ToListAsync(cancellationToken);
        return (items, total);
    }

    public void AddPriceList(PriceList priceList) => db.PriceLists.Add(priceList);

    public void AddItem(PriceListItem item) => db.PriceListItems.Add(item);

    public void AddHistory(SkuPriceHistory history) => db.SkuPriceHistory.Add(history);

    private static readonly Dictionary<string, (string Message, string Code)> OverlapRules = new(StringComparer.Ordinal)
    {
        ["ex_price_list_items_no_overlap"] = ("Prices for this SKU overlap another price in the list for these dates.", "price_overlap"),
        ["ex_price_lists_one_default_per_shop"] = ("Another active default price list already covers these dates for this shop.", "default_price_list_overlap"),
    };

    public Task SaveChangesAsync(CancellationToken cancellationToken) => DeferredConstraintSaver.SaveAsync(db, OverlapRules, cancellationToken);

    public Task<Dictionary<Guid, string>> GetMemberNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        db.Users
            .Where(u => userIds.Contains(u.UserId) && db.TenantUsers.Any(m => m.UserId == u.UserId))
            .ToDictionaryAsync(u => u.UserId, u => u.FullName ?? u.Email ?? "User", cancellationToken);

    private static IQueryable<ProductSku> WithDetails(IQueryable<ProductSku> query) =>
        query.Include(x => x.Product).Include(x => x.Variant).Include(x => x.PackagingOption).ThenInclude(p => p.SellingUnit).AsSplitQuery();

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
}
