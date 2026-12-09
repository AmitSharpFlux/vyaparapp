using System.Text.RegularExpressions;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Pricing.DTOs;
using Vyapar.Api.Modules.Products;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Pricing;
using Vyapar.Domain.Entities.Pricing;
using Vyapar.Domain.Entities.Shops;
using static Vyapar.Api.Modules.Products.ProductCategoryService;
using Vyapar.Application.Caching;

namespace Vyapar.Api.Modules.Pricing;

/// <summary>
/// Price lists of the active shop: create, edit, activate, set default and copy. At most one active default list
/// may apply on any date (enforced by the service and by a database exclusion constraint).
/// </summary>
public sealed partial class PriceListService(IPricingRepository pricing, PricingContext context, PermissionGuard guard, ITenantCache cache)
{
    public async Task<IReadOnlyList<PriceListResponse>> ListAsync(PriceListQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        await guard.RequireAsync(PermissionCodes.PricingView, cancellationToken);
        var today = await context.TodayAsync(cancellationToken);
        var key = $"price-lists:{today:yyyyMMdd}:{query.IsActive}:{query.PriceListType?.Trim().ToLowerInvariant()}:{CatalogueText.Clean(query.Search)?.ToLowerInvariant()}";
        return await cache.GetOrCreateAsync(key, [CacheRegion.Pricing], perShop: true, ct => LoadListAsync(query, today, ct), cancellationToken);
    }

    private async Task<IReadOnlyList<PriceListResponse>> LoadListAsync(PriceListQuery query, DateOnly today, CancellationToken cancellationToken)
    {
        IEnumerable<PriceList> lists = await pricing.ListPriceListsAsync(context.ShopId, cancellationToken);
        if (query.IsActive is bool active)
        {
            lists = lists.Where(x => x.IsActive == active);
        }

        if (!string.IsNullOrWhiteSpace(query.PriceListType))
        {
            lists = lists.Where(x => string.Equals(x.PriceListType, query.PriceListType.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        if (CatalogueText.Clean(query.Search) is { } term)
        {
            lists = lists.Where(x => x.PriceListName.Contains(term, StringComparison.OrdinalIgnoreCase) || x.PriceListCode.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        var result = lists.ToList();
        var counts = await pricing.CountPricedSkusAsync(result.Select(x => x.PriceListId).ToList(), today, cancellationToken);
        return result.Select(x => Map(x, today, counts.GetValueOrDefault(x.PriceListId))).ToList();
    }

    public async Task<PriceListResponse> GetAsync(Guid priceListId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.PricingView, cancellationToken);
        var today = await context.TodayAsync(cancellationToken);
        return await cache.GetOrCreateAsync($"price-list:{priceListId:N}:{today:yyyyMMdd}", [CacheRegion.Pricing], perShop: true,
            async ct => await ResponseAsync(await context.FindListAsync(priceListId, ct), ct), cancellationToken);
    }

    public async Task<PriceListResponse> CreateAsync(CreatePriceListRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.PricingManage, cancellationToken);
        var settings = await context.SettingsAsync(cancellationToken);
        var today = await context.TodayAsync(cancellationToken);
        var errors = new Dictionary<string, string[]>();
        var name = ValidateName(request.PriceListName, errors);
        var code = ValidateCode(request.PriceListCode, required: false, errors);
        var type = ValidateType(request.PriceListType, errors);
        var currency = ValidateCurrency(request.CurrencyCode ?? settings.CurrencyCode ?? "INR", errors);
        var from = request.EffectiveFrom ?? today;
        ValidateDates(from, request.EffectiveTo, errors);
        ValidateDescription(request.Description, errors);
        ThrowIfAny(errors);
        if (code is not null && await pricing.PriceListCodeExistsAsync(context.ShopId, code, null, cancellationToken))
        {
            throw new RequestValidationException(nameof(request.PriceListCode), "This shop already has a price list with this code.");
        }

        code ??= await GenerateCodeAsync(name!, cancellationToken);
        if (request.IsDefault)
        {
            await RejectDefaultOverlapAsync(from, request.EffectiveTo, null, cancellationToken);
        }

        var list = new PriceList
        {
            TenantId = context.TenantId,
            ShopId = context.ShopId,
            PriceListCode = code,
            PriceListName = name!,
            Description = CatalogueText.Clean(request.Description),
            PriceListType = type!,
            CurrencyCode = currency!,
            EffectiveFrom = from,
            EffectiveTo = request.EffectiveTo,
            IsDefault = request.IsDefault,
            CreatedByUserId = context.UserId,
        };
        pricing.AddPriceList(list);
        await pricing.SaveChangesAsync(cancellationToken);
        return await ResponseAsync(list, cancellationToken);
    }

    public async Task<PriceListResponse> UpdateAsync(Guid priceListId, UpdatePriceListRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.PricingManage, cancellationToken);
        var list = await context.FindListAsync(priceListId, cancellationToken);
        await pricing.LockPriceListAsync(priceListId, cancellationToken);
        var errors = new Dictionary<string, string[]>();
        var name = ValidateName(request.PriceListName, errors);
        var code = ValidateCode(request.PriceListCode, required: true, errors);
        var type = ValidateType(request.PriceListType, errors);
        var currency = ValidateCurrency(request.CurrencyCode, errors);
        ValidateDates(request.EffectiveFrom, request.EffectiveTo, errors);
        ValidateDescription(request.Description, errors);
        ThrowIfAny(errors);
        if (code != list.PriceListCode && await pricing.PriceListCodeExistsAsync(context.ShopId, code!, priceListId, cancellationToken))
        {
            throw new RequestValidationException(nameof(request.PriceListCode), "This shop already has a price list with this code.");
        }

        if (currency != list.CurrencyCode && (await pricing.ListActiveItemsAsync(priceListId, null, cancellationToken)).Count > 0)
        {
            throw new BusinessRuleViolationException("The currency cannot change while the list has prices. Copy the list instead.", "currency_locked");
        }

        if (list.IsDefault && list.IsActive)
        {
            await RejectDefaultOverlapAsync(request.EffectiveFrom, request.EffectiveTo, priceListId, cancellationToken);
        }

        list.PriceListName = name!;
        list.PriceListCode = code!;
        list.PriceListType = type!;
        list.CurrencyCode = currency!;
        list.Description = CatalogueText.Clean(request.Description);
        list.EffectiveFrom = request.EffectiveFrom;
        list.EffectiveTo = request.EffectiveTo;
        list.UpdatedAt = DateTimeOffset.UtcNow;
        await pricing.SaveChangesAsync(cancellationToken);
        return await ResponseAsync(list, cancellationToken);
    }

    /// <summary>Reactivating a default list is refused while another active default overlaps it.</summary>
    public async Task<PriceListResponse> SetActivationAsync(Guid priceListId, bool isActive, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.PricingManage, cancellationToken);
        var list = await context.FindListAsync(priceListId, cancellationToken);
        if (list.IsActive != isActive)
        {
            if (isActive && list.IsDefault)
            {
                await RejectDefaultOverlapAsync(list.EffectiveFrom, list.EffectiveTo, priceListId, cancellationToken);
            }

            list.IsActive = isActive;
            list.UpdatedAt = DateTimeOffset.UtcNow;
            await pricing.SaveChangesAsync(cancellationToken);
        }

        return await ResponseAsync(list, cancellationToken);
    }

    /// <summary>Makes the list the shop's default; overlapping default lists stop being default (explicitly reported).</summary>
    public async Task<SetDefaultPriceListResponse> SetDefaultAsync(Guid priceListId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.PricingManage, cancellationToken);
        var list = await context.FindListAsync(priceListId, cancellationToken);
        if (!list.IsActive)
        {
            throw new BusinessRuleViolationException("Activate the price list before making it the default.", "price_list_inactive");
        }

        var replaced = await pricing.FindOverlappingDefaultsAsync(context.ShopId, list.EffectiveFrom, list.EffectiveTo, priceListId, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        foreach (var other in replaced)
        {
            other.IsDefault = false;
            other.UpdatedAt = now;
        }

        list.IsDefault = true;
        list.UpdatedAt = now;
        await pricing.SaveChangesAsync(cancellationToken);
        return new SetDefaultPriceListResponse(await ResponseAsync(list, cancellationToken), replaced.Select(x => x.PriceListCode).ToList());
    }

    /// <summary>
    /// Copies the prices in effect in the source list (on the new list's start date) into a new list, optionally
    /// adjusted by a percentage. Every copied price gets a history row.
    /// </summary>
    public async Task<CopyPriceListResponse> CopyAsync(Guid priceListId, CopyPriceListRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.PricingManage, cancellationToken);
        var source = await context.FindListAsync(priceListId, cancellationToken);
        var today = await context.TodayAsync(cancellationToken);
        var errors = new Dictionary<string, string[]>();
        var name = ValidateName(request.PriceListName, errors);
        var code = ValidateCode(request.PriceListCode, required: false, errors);
        var type = ValidateType(request.PriceListType ?? source.PriceListType, errors);
        var from = request.EffectiveFrom ?? (source.EffectiveFrom > today ? source.EffectiveFrom : today);
        ValidateDates(from, request.EffectiveTo, errors);
        if (from < today)
        {
            Error(errors, nameof(request.EffectiveFrom), "A copied list starts today or later.");
        }

        if (request.AdjustmentPercent is decimal pct && (pct <= -100 || pct > 1000))
        {
            Error(errors, nameof(request.AdjustmentPercent), "Use a percentage above -100 and up to 1000.");
        }

        var step = request.RoundTo ?? 0.01m;
        if (!PricingRules.RoundingSteps.Contains(step))
        {
            Error(errors, nameof(request.RoundTo), "Use 0.01, 0.05, 0.10, 0.50, 1, 5 or 10.");
        }

        ThrowIfAny(errors);
        if (code is not null && await pricing.PriceListCodeExistsAsync(context.ShopId, code, null, cancellationToken))
        {
            throw new RequestValidationException(nameof(request.PriceListCode), "This shop already has a price list with this code.");
        }

        var copy = new PriceList
        {
            TenantId = source.TenantId,
            ShopId = source.ShopId,
            PriceListCode = code ?? await GenerateCodeAsync(name!, cancellationToken),
            PriceListName = name!,
            Description = $"Copy of {source.PriceListName}",
            PriceListType = type!,
            CurrencyCode = source.CurrencyCode,
            EffectiveFrom = from,
            EffectiveTo = request.EffectiveTo,
            CreatedByUserId = context.UserId,
        };
        pricing.AddPriceList(copy);
        var sourceItems = (await pricing.ListActiveItemsAsync(priceListId, null, cancellationToken)).Where(i => i.IsEffectiveOn(from)).ToList();
        var changes = new PriceChangeSet(pricing, copy, [], context.UserId, PriceChangeSources.Copy, $"Copied from {source.PriceListCode}", Guid.CreateVersion7());
        var invalid = new List<string>();
        foreach (var item in sourceItems)
        {
            var price = request.AdjustmentPercent is decimal p ? PricingRules.Adjust(item.SellingPrice, BulkPriceModes.Percentage, p, step) : item.SellingPrice;
            if (PricingRules.PriceProblem(price) is not null)
            {
                invalid.Add(item.ProductSkuId.ToString());
                continue;
            }

            changes.Set(item.ProductSkuId, price, item.MinSellingQuantity, from);
        }

        if (invalid.Count > 0)
        {
            throw new BusinessRuleViolationException($"{invalid.Count} copied prices would not be valid (zero or below). Use a smaller reduction.", "invalid_copied_prices");
        }

        await pricing.SaveChangesAsync(cancellationToken);
        return new CopyPriceListResponse(await ResponseAsync(copy, cancellationToken), changes.ChangeCount);
    }

    internal async Task<PriceListResponse> ResponseAsync(PriceList list, CancellationToken cancellationToken)
    {
        var today = await context.TodayAsync(cancellationToken);
        var counts = await pricing.CountPricedSkusAsync([list.PriceListId], today, cancellationToken);
        return Map(list, today, counts.GetValueOrDefault(list.PriceListId));
    }

    private static PriceListResponse Map(PriceList x, DateOnly today, int pricedCount) => new(
        x.PriceListId, x.ShopId, x.PriceListCode, x.PriceListName, x.Description, x.PriceListType, x.CurrencyCode,
        x.EffectiveFrom, x.EffectiveTo, x.IsDefault, x.IsActive, x.IsActive && x.IsEffectiveOn(today), pricedCount,
        x.CreatedByUserId, x.CreatedAt, x.UpdatedAt);

    private async Task RejectDefaultOverlapAsync(DateOnly from, DateOnly? to, Guid? excludeId, CancellationToken cancellationToken)
    {
        var overlapping = await pricing.FindOverlappingDefaultsAsync(context.ShopId, from, to, excludeId, cancellationToken);
        if (overlapping.Count > 0)
        {
            throw new BusinessRuleViolationException(
                $"The default price list {overlapping[0].PriceListCode} already applies on these dates. Use 'set default' to replace it, or change the dates.",
                "default_price_list_overlap",
                new { conflictingPriceListIds = overlapping.Select(x => x.PriceListId) });
        }
    }

    private async Task<string> GenerateCodeAsync(string name, CancellationToken cancellationToken)
    {
        var baseCode = CatalogueText.CodeFromName(name, "PL", 24);
        var code = baseCode;
        for (var n = 2; await pricing.PriceListCodeExistsAsync(context.ShopId, code, null, cancellationToken); n++)
        {
            code = $"{baseCode}-{n}";
        }

        return code;
    }

    private static string? ValidateName(string? value, Dictionary<string, string[]> errors)
    {
        var name = CatalogueText.Clean(value);
        if (name is null || name.Length > 100)
        {
            Error(errors, nameof(CreatePriceListRequest.PriceListName), "Enter a name of at most 100 characters.");
        }

        return name;
    }

    private static string? ValidateCode(string? value, bool required, Dictionary<string, string[]> errors)
    {
        var code = CatalogueText.Clean(value)?.ToUpperInvariant();
        if (code is null)
        {
            if (required)
            {
                Error(errors, nameof(CreatePriceListRequest.PriceListCode), "Price list code is required.");
            }

            return null;
        }

        if (!CodePattern().IsMatch(code))
        {
            Error(errors, nameof(CreatePriceListRequest.PriceListCode), "Use 1–30 letters, digits, '-' or '_'.");
        }

        return code;
    }

    private static string? ValidateType(string? value, Dictionary<string, string[]> errors)
    {
        var type = value?.Trim().ToLowerInvariant();
        if (type is null || !PriceListTypes.All.Contains(type))
        {
            Error(errors, nameof(CreatePriceListRequest.PriceListType), "Use retail, wholesale, distributor or special.");
        }

        return type;
    }

    private static string? ValidateCurrency(string? value, Dictionary<string, string[]> errors)
    {
        var currency = value?.Trim().ToUpperInvariant();
        if (currency is null || !ShopReferenceData.Currencies.Any(c => c.Code == currency))
        {
            Error(errors, nameof(CreatePriceListRequest.CurrencyCode), "Choose a supported currency.");
        }

        return currency;
    }

    private static void ValidateDates(DateOnly from, DateOnly? to, Dictionary<string, string[]> errors)
    {
        if (to is DateOnly end && end < from)
        {
            Error(errors, nameof(CreatePriceListRequest.EffectiveTo), "The end date must be on or after the start date.");
        }
    }

    private static void ValidateDescription(string? value, Dictionary<string, string[]> errors)
    {
        if (value is { Length: > 500 })
        {
            Error(errors, nameof(CreatePriceListRequest.Description), "Description must be at most 500 characters.");
        }
    }

    [GeneratedRegex("^[A-Z0-9][A-Z0-9_-]{0,29}$")]
    private static partial Regex CodePattern();
}
