using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Pricing.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Pricing;
using Vyapar.Domain.Entities.Customers;
using Vyapar.Domain.Entities.Pricing;
using Vyapar.Domain.Entities.Products;
using Vyapar.Application.Caching;

namespace Vyapar.Api.Modules.Pricing;

/// <summary>A pricing request for the active tenant and shop.</summary>
/// <param name="Lines">SKUs with quantities (selling units).</param>
/// <param name="PriceListId">An explicitly selected list (replaces the assigned and default lists).</param>
public sealed record PricingQuery(Guid? CustomerId, IReadOnlyList<(Guid SkuId, decimal? Quantity)> Lines, DateOnly? PricingDate, Guid? PriceListId, PricingOverrideInput? Override);

/// <summary>
/// The pricing engine: loads the applicable rules and prices for the active tenant and shop, and lets
/// <see cref="PricingRuleEvaluator"/> decide. Priority: transaction override › customer-specific price › customer-type
/// rule › customer's assigned price list › selected or shop default price list. Effective dates and active flags are
/// applied when loading; quantities and conflicts are judged by the evaluator. Nothing is ever written here: one-time
/// overrides only shape the returned result, with an audit record for the future order line to store.
/// <para>
/// Price locking (future orders): an order line stores the resolved price, the rule or price-list item it came
/// from, and <c>ResolvedAt</c> at the shop's lock point (<c>order_price_lock_mode</c>); later rule or price changes
/// never alter it.
/// </para>
/// </summary>
public sealed class PricingEngineService(
    IPricingRepository pricing,
    ICustomerPricingRepository customerPricing,
    PricingContext context,
    PermissionGuard guard,
    TimeProvider clock,
    ITenantCache cache)
{
    /// <summary>Pricing depends on prices and rules, the SKU catalogue and shop settings (currency, time zone).</summary>
    private static readonly CacheRegion[] PricingRegions = [CacheRegion.Pricing, CacheRegion.Catalogue, CacheRegion.Settings];

    public const int MaxLines = 200;

    /// <summary>Final prices for a customer (optional) and quantities: the full priority chain.</summary>
    public async Task<IReadOnlyList<ResolvedPriceResponse>> ResolveCustomerPricesAsync(ResolveCustomerSkuPriceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.PricingView, cancellationToken);
        if (request.Lines.Count is 0 or > MaxLines)
        {
            throw new RequestValidationException(nameof(request.Lines), $"Give between 1 and {MaxLines} lines.");
        }

        PricingOverrideInput? over = null;
        if (request.Override is { } o)
        {
            await guard.RequireAsync(PermissionCodes.PricingOverride, cancellationToken);
            if (request.Lines.Count != 1)
            {
                throw new RequestValidationException(nameof(request.Override), "An override applies to a single line.");
            }

            if (PricingRules.PriceProblem(o.Price) is { } problem)
            {
                throw new RequestValidationException("Override.Price", problem);
            }

            var reason = o.Reason?.Trim();
            if (string.IsNullOrEmpty(reason))
            {
                throw new RequestValidationException("Override.Reason", "Give a reason for the override.");
            }

            over = new PricingOverrideInput(o.Price, reason, context.UserId, clock.GetUtcNow());
        }

        var query = new PricingQuery(request.CustomerId, request.Lines.Select(l => (l.ProductSkuId, (decimal?)(l.Quantity ?? 1m))).ToList(), request.PricingDate, request.PriceListId, over);
        if (over is not null) return await ResolveAsync(query, cancellationToken);

        // Read-only lookups are cached per shop; the key carries the pricing date so a new day never sees yesterday's prices.
        var date = request.PricingDate ?? await context.TodayAsync(cancellationToken);
        var key = $"price:customer:{request.CustomerId:N}:{request.PriceListId:N}:{date:yyyyMMdd}:"
            + string.Join(',', query.Lines.Select(l => $"{l.SkuId:N}x{l.Quantity?.ToString(System.Globalization.CultureInfo.InvariantCulture)}"));
        var now = clock.GetUtcNow();
        var cached = await cache.GetOrCreateAsync(key, PricingRegions, perShop: true, ct => ResolveAsync(query, ct), cancellationToken);
        return cached.Select(r => r with { ResolvedAt = now }).ToList();
    }

    /// <summary>Price-list resolution without a customer (Prompt 09 contract), through the same engine.</summary>
    public async Task<IReadOnlyList<SkuPriceResolution>> ResolveAsync(ResolveSkuPriceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.PricingView, cancellationToken);
        var ids = new List<Guid>();
        if (request.ProductSkuId is Guid single)
        {
            ids.Add(single);
        }

        ids.AddRange(request.ProductSkuIds ?? []);
        ids = ids.Distinct().ToList();
        if (ids.Count is 0 or > MaxLines)
        {
            throw new RequestValidationException(nameof(request.ProductSkuIds), $"Give between 1 and {MaxLines} SKUs.");
        }

        // No quantity: list minimums are reported (MinSellingQuantity), not enforced, as before.
        var date = request.AsOfDate ?? await context.TodayAsync(cancellationToken);
        var key = $"price:list:{request.PriceListId:N}:{date:yyyyMMdd}:" + string.Join(',', ids.Select(id => id.ToString("N")));
        var now = clock.GetUtcNow();
        var results = (await cache.GetOrCreateAsync(key, PricingRegions, perShop: true,
                ct => ResolveAsync(new PricingQuery(null, ids.Select(id => (id, (decimal?)null)).ToList(), request.AsOfDate, request.PriceListId, null), ct), cancellationToken))
            .Select(r => r with { ResolvedAt = now }).ToList();
        return results.Select(r => new SkuPriceResolution(
            r.Status, r.ProductSkuId, r.SkuCode, r.PriceListId, r.PriceListCode, r.PriceListItemId, r.SellingPrice, r.CurrencyCode, r.ListMinQuantity, r.ListEffectiveFrom, r.ListEffectiveTo,
            r.PricingDate, r.PricingSource switch
            {
                PricingSourceCodes.ShopDefaultPriceList => PricingSources.DefaultPriceList,
                PricingSourceCodes.SelectedPriceList => PricingSources.SelectedPriceList,
                _ => null,
            },
            r.Message, r.ResolvedAt)).ToList();
    }

    /// <summary>Like resolution of one line, but throws (409 <c>price_not_available</c>) when no price applies.</summary>
    public async Task<ResolvedPriceResponse> RequirePriceAsync(Guid productSkuId, Guid? customerId, decimal quantity, DateOnly? pricingDate, CancellationToken cancellationToken)
    {
        var result = (await ResolveAsync(new PricingQuery(customerId, [(productSkuId, (decimal?)quantity)], pricingDate, null, null), cancellationToken))[0];
        return result.Status == ResolvedPriceStatuses.Priced
            ? result
            : throw new BusinessRuleViolationException(result.Message, "price_not_available", result);
    }

    /// <summary>The standard (price-list) price per SKU for a customer, ignoring customer and type rules.</summary>
    public async Task<Dictionary<Guid, ListPrice>> StandardPricesAsync(Guid? customerId, IReadOnlyCollection<Guid> skuIds, DateOnly asOf, CancellationToken cancellationToken)
    {
        var (assigned, baseList, _, _, _) = await ListsAsync(customerId, null, asOf, [], cancellationToken);
        var result = new Dictionary<Guid, ListPrice>();
        foreach (var skuId in skuIds)
        {
            var price = await ListPriceAsync(assigned, skuId, asOf, cancellationToken) ?? await ListPriceAsync(baseList, skuId, asOf, cancellationToken);
            if (price is not null)
            {
                result[skuId] = price;
            }
        }

        return result;
    }

    /// <summary>The single resolution procedure behind every pricing endpoint.</summary>
    public async Task<IReadOnlyList<ResolvedPriceResponse>> ResolveAsync(PricingQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var date = query.PricingDate ?? await context.TodayAsync(cancellationToken);
        var resolvedAt = clock.GetUtcNow();
        var settings = await context.SettingsAsync(cancellationToken);
        var shopCurrency = settings.CurrencyCode ?? "INR";
        var skuIds = query.Lines.Select(l => l.SkuId).Distinct().ToList();
        var skus = (await pricing.GetSkusAsync(skuIds, cancellationToken)).ToDictionary(s => s.ProductSkuId);

        Customer? customer = null;
        if (query.CustomerId is Guid customerId)
        {
            customer = await customerPricing.GetCustomerAsync(customerId, cancellationToken);
            if (customer is null)
            {
                return query.Lines.Select(l => Empty(ResolvedPriceStatuses.CustomerNotFound, l, null, null, date, resolvedAt, "The customer does not exist.")).ToList();
            }
        }

        var notes = new List<string>();
        var (assigned, baseList, _, missingStatus, missingMessage) = await ListsAsync(customer?.CustomerId, query.PriceListId, date, notes, cancellationToken);
        var customerRules = customer is null ? [] : await customerPricing.CustomerRulesOnAsync(context.ShopId, customer.CustomerId, skuIds, date, cancellationToken);
        var typeRules = customer is null ? [] : await customerPricing.TypeRulesOnAsync(context.ShopId, customer.CustomerTypeId, skuIds, date, cancellationToken);

        var results = new List<ResolvedPriceResponse>();
        foreach (var line in query.Lines)
        {
            if (!skus.TryGetValue(line.SkuId, out var sku))
            {
                results.Add(Empty(ResolvedPriceStatuses.SkuNotFound, line, customer, null, date, resolvedAt, "The SKU does not exist."));
                continue;
            }

            if (!sku.IsActive)
            {
                results.Add(Empty(ResolvedPriceStatuses.SkuInactive, line, customer, sku.SkuCode, date, resolvedAt, $"{sku.SkuCode} is inactive and cannot be priced."));
                continue;
            }

            if (line.Quantity is decimal qty && (qty <= 0 || decimal.Round(qty, 4) != qty))
            {
                results.Add(Empty(ResolvedPriceStatuses.InvalidQuantity, line, customer, sku.SkuCode, date, resolvedAt, "The quantity must be greater than zero with at most 4 decimal places."));
                continue;
            }

            var assignedPrice = await ListPriceAsync(assigned, sku.ProductSkuId, date, cancellationToken);
            var lineNotes = new List<string>(notes);
            if (assigned is not null && assignedPrice is null)
            {
                lineNotes.Add($"The customer's price list {assigned.List.PriceListName} has no price for {sku.SkuCode}; using the next level.");
            }

            var basePrice = await ListPriceAsync(baseList, sku.ProductSkuId, date, cancellationToken);
            var baseMessage = baseList is not null && basePrice is null
                ? $"{sku.SkuCode} has no price in {baseList.List.PriceListName} on {date:yyyy-MM-dd}."
                : missingMessage;
            var inputs = new PricingInputs(
                line.Quantity,
                shopCurrency,
                customerRules.Where(r => r.ProductSkuId == sku.ProductSkuId).ToList(),
                typeRules.Where(r => r.ProductSkuId == sku.ProductSkuId).ToList(),
                assignedPrice,
                lineNotes,
                basePrice,
                baseList is not null ? ResolvedPriceStatuses.MissingPrice : missingStatus,
                baseMessage,
                query.Override);
            results.Add(Map(PricingRuleEvaluator.Evaluate(inputs), line, customer, sku, date, resolvedAt, baseList?.List));
        }

        return results;
    }

    private sealed record SourcedList(PriceList List, string Source);

    /// <summary>The customer's assigned list and the base list (selected or default), or why there is none.</summary>
    private async Task<(SourcedList? Assigned, SourcedList? Base, string? BaseSource, string MissingStatus, string MissingMessage)> ListsAsync(
        Guid? customerId, Guid? selectedListId, DateOnly date, List<string> notes, CancellationToken cancellationToken)
    {
        if (selectedListId is Guid id)
        {
            var list = await pricing.GetPriceListAsync(id, cancellationToken);
            if (list is null || list.ShopId != context.ShopId)
            {
                return (null, null, null, ResolvedPriceStatuses.PriceListNotApplicable, "The price list does not belong to this shop.");
            }

            return !list.IsActive || !list.IsEffectiveOn(date)
                ? (null, null, null, ResolvedPriceStatuses.PriceListNotApplicable, $"{list.PriceListName} is not active on {date:yyyy-MM-dd}.")
                : (null, new SourcedList(list, PricingSourceCodes.SelectedPriceList), PricingSourceCodes.SelectedPriceList, ResolvedPriceStatuses.MissingPrice, string.Empty);
        }

        SourcedList? assigned = null;
        if (customerId is Guid customer)
        {
            var assignment = await customerPricing.AssignmentOnAsync(context.ShopId, customer, date, cancellationToken);
            if (assignment is not null)
            {
                if (assignment.PriceList.IsActive && assignment.PriceList.IsEffectiveOn(date))
                {
                    assigned = new SourcedList(assignment.PriceList, PricingSourceCodes.CustomerPriceList);
                }
                else
                {
                    notes.Add($"The customer's price list {assignment.PriceList.PriceListName} is not active on {date:yyyy-MM-dd}; using the shop default.");
                }
            }
        }

        var defaultList = await pricing.FindDefaultPriceListAsync(context.ShopId, date, cancellationToken);
        return defaultList is null
            ? (assigned, null, null, ResolvedPriceStatuses.NoPriceList, $"This shop has no active default price list on {date:yyyy-MM-dd}.")
            : (assigned, new SourcedList(defaultList, PricingSourceCodes.ShopDefaultPriceList), PricingSourceCodes.ShopDefaultPriceList, ResolvedPriceStatuses.MissingPrice, string.Empty);
    }

    private async Task<ListPrice?> ListPriceAsync(SourcedList? list, Guid skuId, DateOnly date, CancellationToken cancellationToken)
    {
        if (list is null)
        {
            return null;
        }

        var item = await pricing.FindEffectiveItemAsync(list.List.PriceListId, skuId, date, cancellationToken);
        return item is null
            ? null
            : new ListPrice(list.Source, list.List.PriceListId, list.List.PriceListCode, list.List.PriceListName, item.PriceListItemId, item.SellingPrice, list.List.CurrencyCode, item.MinSellingQuantity, item.EffectiveFrom, item.EffectiveTo);
    }

    private static ResolvedPriceResponse Map(PriceDecision d, (Guid SkuId, decimal? Quantity) line, Customer? customer, ProductSku sku, DateOnly date, DateTimeOffset resolvedAt, PriceList? baseList)
    {
        var standard = d.StandardPrice;
        decimal? discount = null;
        decimal? discountPercent = null;
        if (d.SellingPrice is decimal selling && standard is not null && standard.CurrencyCode == d.CurrencyCode)
        {
            discount = standard.Price - selling;
            discountPercent = standard.Price == 0 ? null : decimal.Round(discount.Value / standard.Price * 100m, 2);
        }

        // Missing-price results still name the list that was consulted (as in Prompt 09).
        var listForReport = d.PriceListUsed;
        return new ResolvedPriceResponse(
            d.Status,
            line.SkuId,
            sku.SkuCode,
            customer?.CustomerId,
            customer?.CustomerTypeId,
            line.Quantity,
            date,
            d.SellingPrice,
            standard?.Price,
            discount,
            discountPercent,
            d.SellingPrice is decimal p && line.Quantity is decimal q ? decimal.Round(p * q, 2, MidpointRounding.AwayFromZero) : null,
            d.CurrencyCode ?? (d.Status == ResolvedPriceStatuses.MissingPrice ? baseList?.CurrencyCode : null),
            d.PricingSource,
            d.Rule,
            listForReport?.PriceListId ?? (d.Status == ResolvedPriceStatuses.MissingPrice ? baseList?.PriceListId : null),
            listForReport?.PriceListCode ?? (d.Status == ResolvedPriceStatuses.MissingPrice ? baseList?.PriceListCode : null),
            listForReport?.PriceListItemId,
            standard?.Source,
            d.Conflicts,
            d.Override,
            d.Explanation,
            d.Message,
            resolvedAt)
        {
            ListMinQuantity = listForReport?.MinQuantity,
            ListEffectiveFrom = listForReport?.EffectiveFrom,
            ListEffectiveTo = listForReport?.EffectiveTo,
        };
    }

    private static ResolvedPriceResponse Empty(string status, (Guid SkuId, decimal? Quantity) line, Customer? customer, string? skuCode, DateOnly date, DateTimeOffset resolvedAt, string message) =>
        new(status, line.SkuId, skuCode, customer?.CustomerId, customer?.CustomerTypeId, line.Quantity, date, null, null, null, null, null, null, null, null, null, null, null, null, [], null, [message], message, resolvedAt);
}
