using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Pricing.DTOs;
using Vyapar.Api.Modules.Products;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Pricing;
using Vyapar.Domain.Entities.Pricing;
using static Vyapar.Api.Modules.Products.ProductCategoryService;

namespace Vyapar.Api.Modules.Pricing;

/// <summary>SKU prices within a price list: the pricing grid, and setting or removing one SKU's price.</summary>
public sealed class PriceListItemService(IPricingRepository pricing, PricingContext context, ProductCategoryService categories, PermissionGuard guard)
{
    public async Task<SkuPricesPage> SearchAsync(Guid priceListId, SkuPriceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        await guard.RequireAsync(PermissionCodes.PricingView, cancellationToken);
        var list = await context.FindListAsync(priceListId, cancellationToken);
        var asOf = query.AsOf ?? await context.TodayAsync(cancellationToken);
        IReadOnlyCollection<Guid>? categoryIds = null;
        if (query.CategoryId is Guid categoryId)
        {
            var index = await categories.LoadIndexAsync(cancellationToken);
            categoryIds = index.Find(categoryId) is null
                ? throw new RequestValidationException(nameof(query.CategoryId), "Select a valid category.")
                : index.SubtreeIds(categoryId);
        }

        var filter = query.Prices switch { "priced" => PriceFilter.Priced, "unpriced" => PriceFilter.Unpriced, _ => PriceFilter.All };
        var (skus, items, total) = await pricing.SearchSkuPricesAsync(
            new SkuPriceSearchCriteria(priceListId, asOf, CatalogueText.Clean(query.Search), categoryIds, query.ProductId, filter, query.IncludeInactiveSkus, query.Page, query.PageSize),
            cancellationToken);
        var rows = skus.Select(sku =>
        {
            var skuItems = items.Where(i => i.ProductSkuId == sku.ProductSkuId).ToList();
            var current = skuItems.FirstOrDefault(i => i.IsEffectiveOn(asOf));
            return new SkuPriceRow(PricingRules.Summary(sku), current is null ? null : PricingRules.Map(current), skuItems.Where(i => i.EffectiveFrom > asOf).Select(PricingRules.Map).ToList());
        }).ToList();
        return new SkuPricesPage(priceListId, list.CurrencyCode, asOf, rows, query.Page, query.PageSize, total);
    }

    /// <summary>Sets one SKU's price; the previous price is kept in history.</summary>
    public async Task<SkuPriceChangeResponse> SetPriceAsync(Guid priceListId, UpdateSkuPriceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.PricingManage, cancellationToken);
        var list = await context.FindListAsync(priceListId, cancellationToken);
        await pricing.LockPriceListAsync(priceListId, cancellationToken);
        var today = await context.TodayAsync(cancellationToken);
        var sku = (await pricing.GetSkusAsync([request.ProductSkuId], cancellationToken)).SingleOrDefault();
        var from = request.EffectiveFrom ?? PricingRules.DefaultEffectiveFrom(today, list);
        var errors = new Dictionary<string, string[]>();
        if (sku is null)
        {
            Error(errors, nameof(request.ProductSkuId), "Select a valid SKU.");
        }
        else if (!sku.IsActive)
        {
            Error(errors, nameof(request.ProductSkuId), "The SKU is inactive.");
        }
        else if (PricingRules.MinQuantityProblem(request.MinSellingQuantity, sku) is { } minProblem)
        {
            Error(errors, nameof(request.MinSellingQuantity), minProblem);
        }

        if (PricingRules.PriceProblem(request.SellingPrice) is { } priceProblem)
        {
            Error(errors, nameof(request.SellingPrice), priceProblem);
        }

        if (PricingRules.DateProblem(from, today, list) is { } dateProblem)
        {
            Error(errors, nameof(request.EffectiveFrom), dateProblem);
        }

        ThrowIfAny(errors);
        var items = await pricing.ListActiveItemsAsync(priceListId, [request.ProductSkuId], cancellationToken);
        var reason = CatalogueText.Clean(request.Reason);
        var hasPrice = items.Count > 0;
        if (hasPrice && reason is null)
        {
            throw new RequestValidationException(nameof(request.Reason), "Give a reason for changing the price.");
        }

        var changes = new PriceChangeSet(pricing, list, items, context.UserId, PriceChangeSources.Manual, reason ?? "Initial price", null);
        var changed = changes.Set(request.ProductSkuId, request.SellingPrice, request.MinSellingQuantity, from);
        if (changed)
        {
            await pricing.SaveChangesAsync(cancellationToken);
        }

        return new SkuPriceChangeResponse(changed, Row(sku!, items, from > today ? today : from));
    }

    /// <summary>Removes the SKU's price from a date on; the removal is recorded in history.</summary>
    public async Task<SkuPriceRow> RemovePriceAsync(Guid priceListId, Guid productSkuId, RemoveSkuPriceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.PricingManage, cancellationToken);
        var list = await context.FindListAsync(priceListId, cancellationToken);
        await pricing.LockPriceListAsync(priceListId, cancellationToken);
        var today = await context.TodayAsync(cancellationToken);
        var from = request.EffectiveFrom ?? PricingRules.DefaultEffectiveFrom(today, list);
        var reason = CatalogueText.Clean(request.Reason) ?? throw new RequestValidationException(nameof(request.Reason), "Give a reason for removing the price.");
        if (from < today)
        {
            throw new RequestValidationException(nameof(request.EffectiveFrom), "Prices cannot be removed for past dates.");
        }

        var sku = (await pricing.GetSkusAsync([productSkuId], cancellationToken)).SingleOrDefault() ?? throw new ResourceNotFoundException("SKU not found.");
        var items = await pricing.ListActiveItemsAsync(priceListId, [productSkuId], cancellationToken);
        var changes = new PriceChangeSet(pricing, list, items, context.UserId, PriceChangeSources.Manual, reason, null);
        if (!changes.Remove(productSkuId, from))
        {
            throw new ResourceNotFoundException("This SKU has no price in the list to remove.");
        }

        await pricing.SaveChangesAsync(cancellationToken);
        return Row(sku, items.Where(i => i.IsActive).ToList(), today);
    }

    private static SkuPriceRow Row(Domain.Entities.Products.ProductSku sku, List<PriceListItem> items, DateOnly asOf)
    {
        var current = items.FirstOrDefault(i => i.IsEffectiveOn(asOf));
        return new SkuPriceRow(PricingRules.Summary(sku), current is null ? null : PricingRules.Map(current),
            items.Where(i => i.IsActive && i.EffectiveFrom > asOf).OrderBy(i => i.EffectiveFrom).Select(PricingRules.Map).ToList());
    }
}
