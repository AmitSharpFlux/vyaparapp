using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Gst.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Gst;
using Vyapar.Domain.Entities.Gst;
using Vyapar.Domain.Entities.Shops;
using Vyapar.Application.Caching;

namespace Vyapar.Api.Modules.Gst;

/// <summary>Shop-scoped GST administration and reusable transaction tax calculation.</summary>
public sealed class GstCalculationService(
    IGstRepository gst,
    PermissionGuard guard,
    TimeProvider clock,
    ITenantCache cache)
{
    public async Task<IReadOnlyList<GstTaxRateResponse>> GetRatesAsync(Guid shopId, CancellationToken ct)
    {
        await RequireAnyAsync(ct, PermissionCodes.ShopsView, PermissionCodes.ShopSettingsManage);
        await RequireShopAsync(shopId, ct);
        return await cache.GetOrCreateAsync($"gst-rates:{shopId:N}", [CacheRegion.Settings], perShop: false,
            async token => (IReadOnlyList<GstTaxRateResponse>)(await gst.GetRatesAsync(shopId, token)).Select(GstTaxRateResponse.From).ToList(), ct);
    }

    public async Task<GstTaxRateResponse> GetRateAsync(Guid shopId, Guid rateId, CancellationToken ct)
    {
        await RequireAnyAsync(ct, PermissionCodes.ShopsView, PermissionCodes.ShopSettingsManage);
        await RequireShopAsync(shopId, ct);
        return GstTaxRateResponse.From(await FindRateAsync(shopId, rateId, ct));
    }

    public async Task<GstTaxRateResponse> CreateRateAsync(Guid shopId, GstTaxRateRequest request, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.ShopSettingsManage, ct);
        var shop = await RequireShopAsync(shopId, ct);
        ValidateRate(request.RateCode, request.RateName, request.RatePercentage, request.EffectiveFrom, request.EffectiveTo);
        var code = request.RateCode.Trim().ToUpperInvariant();
        await EnsureNoRateOverlapAsync(shopId, code, request.EffectiveFrom, request.EffectiveTo, null, ct);

        var rate = new GstTaxRate
        {
            TenantId = shop.TenantId,
            ShopId = shop.ShopId,
            RateCode = code,
            RateName = request.RateName.Trim(),
            RatePercentage = request.RatePercentage,
            EffectiveFrom = request.EffectiveFrom,
            EffectiveTo = request.EffectiveTo,
        };
        gst.Add(rate);
        await gst.SaveChangesAsync(ct);
        return GstTaxRateResponse.From(rate);
    }

    public async Task<GstTaxRateResponse> UpdateRateAsync(Guid shopId, Guid rateId, UpdateGstTaxRateRequest request, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.ShopSettingsManage, ct);
        await RequireShopAsync(shopId, ct);
        ValidateRate(request.RateCode, request.RateName, request.RatePercentage, request.EffectiveFrom, request.EffectiveTo);
        var rate = await FindRateAsync(shopId, rateId, ct);
        var code = request.RateCode.Trim().ToUpperInvariant();
        if (rate.RateCode != code)
        {
            throw new RequestValidationException(nameof(request.RateCode), "A rate code identifies a tax class and cannot be changed.");
        }
        var changesCoreTerms = rate.RatePercentage != request.RatePercentage
            || rate.EffectiveFrom != request.EffectiveFrom;
        var changesEndDate = rate.EffectiveTo != request.EffectiveTo;
        if (rate.EffectiveFrom <= Today && changesCoreTerms)
        {
            throw new RequestValidationException(nameof(request), "An effective or historical tax rate is immutable. Add a new dated rate instead.");
        }

        if (rate.EffectiveFrom > Today && (changesCoreTerms || changesEndDate) && request.EffectiveFrom <= Today)
        {
            throw new RequestValidationException(nameof(request.EffectiveFrom), "A scheduled rate cannot be moved into the past.");
        }

        if (rate.EffectiveFrom <= Today && changesEndDate
            && ((rate.EffectiveTo is DateOnly previousEnd && previousEnd < Today)
                || (request.EffectiveTo is DateOnly newEnd && newEnd < Today)))
        {
            throw new RequestValidationException(nameof(request.EffectiveTo), "An expired rate period cannot be changed.");
        }

        await EnsureNoRateOverlapAsync(shopId, code, request.EffectiveFrom, request.EffectiveTo, rateId, ct);
        rate.RateCode = code;
        rate.RateName = request.RateName.Trim();
        rate.RatePercentage = request.RatePercentage;
        rate.EffectiveFrom = request.EffectiveFrom;
        rate.EffectiveTo = request.EffectiveTo;
        rate.UpdatedAt = clock.GetUtcNow();
        await gst.SaveChangesAsync(ct);
        return GstTaxRateResponse.From(rate);
    }

    public async Task<IReadOnlyList<ProductTaxConfigurationResponse>> GetConfigurationsAsync(
        Guid shopId, Guid productId, CancellationToken ct)
    {
        await RequireAnyAsync(ct, PermissionCodes.ProductsView, PermissionCodes.ShopSettingsManage);
        await RequireShopAsync(shopId, ct);
        if (!await gst.ProductExistsAsync(productId, ct))
        {
            throw new ResourceNotFoundException("Product not found.");
        }

        return (await gst.GetConfigurationsAsync(shopId, productId, ct))
            .Select(configuration => ProductTaxConfigurationResponse.From(configuration)).ToList();
    }

    public async Task<ProductTaxConfigurationResponse> GetApplicableConfigurationAsync(
        Guid shopId, Guid productId, Guid productSkuId, DateOnly? asOfDate, CancellationToken ct)
    {
        await RequireAnyAsync(ct, PermissionCodes.ProductsView, PermissionCodes.ShopSettingsManage);
        var shop = await RequireShopAsync(shopId, ct);
        if (!await gst.SkuBelongsToProductAsync(productId, productSkuId, ct))
        {
            throw new ResourceNotFoundException("Product SKU not found.");
        }

        var data = (await gst.GetSkuTaxDataAsync(shopId, [productSkuId], ct)).SingleOrDefault()
            ?? throw new ResourceNotFoundException("Product SKU not found.");
        var configuration = SelectConfiguration(data);
        if (configuration is null)
        {
            throw new ResourceNotFoundException("No GST configuration exists for this product or SKU.");
        }

        var date = asOfDate ?? Today;
        var applicableRate = SelectApplicableRate(configuration, date, shop.Setting?.GstEnabled == true,
            await gst.GetRatesAsync(shopId, ct));
        return ProductTaxConfigurationResponse.From(configuration, applicableRate);
    }

    public async Task<ProductTaxConfigurationResponse> SaveConfigurationAsync(
        Guid shopId, Guid productId, ProductTaxConfigurationRequest request, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.ShopSettingsManage, ct);
        var shop = await RequireShopAsync(shopId, ct);
        if (!await gst.ProductExistsAsync(productId, ct))
        {
            throw new ResourceNotFoundException("Product not found.");
        }

        if (request.ProductSkuId is Guid skuId && !await gst.SkuBelongsToProductAsync(productId, skuId, ct))
        {
            throw new ResourceNotFoundException("Product SKU not found.");
        }

        var hsnSacCode = string.IsNullOrWhiteSpace(request.HsnSacCode) ? null : request.HsnSacCode.Trim();
        if (request.IsTaxExempt == (request.GstTaxRateId is not null))
        {
            throw new RequestValidationException(nameof(request.GstTaxRateId), "Select a GST rate or mark the product as tax exempt.");
        }

        GstTaxRate? rate = null;
        if (request.GstTaxRateId is Guid rateId)
        {
            rate = await FindRateAsync(shopId, rateId, ct);
        }

        var configuration = await gst.GetConfigurationAsync(shopId, productId, request.ProductSkuId, ct);
        if (configuration is null)
        {
            configuration = new ProductTaxConfiguration
            {
                TenantId = shop.TenantId,
                ShopId = shop.ShopId,
                ProductId = productId,
                ProductSkuId = request.ProductSkuId,
            };
            gst.Add(configuration);
        }

        configuration.GstTaxRateId = rate?.GstTaxRateId;
        configuration.GstTaxRate = rate;
        configuration.IsTaxExempt = request.IsTaxExempt;
        configuration.HsnSacCode = hsnSacCode;
        configuration.UpdatedAt = clock.GetUtcNow();
        await gst.SaveChangesAsync(ct);
        return ProductTaxConfigurationResponse.From(configuration);
    }

    public async Task<GstCalculationResponse> CalculateAsync(Guid shopId, GstCalculationRequest request, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.PricingView, ct);
        var shop = await RequireShopAsync(shopId, ct);
        if (string.IsNullOrWhiteSpace(shop.State) || string.IsNullOrWhiteSpace(request.PlaceOfSupplyState))
        {
            throw new RequestValidationException(nameof(request.PlaceOfSupplyState), "Shop state and place of supply are required.");
        }

        foreach (var line in request.Lines)
        {
            if (line.ProductSkuId == Guid.Empty || line.Quantity <= 0 || decimal.Round(line.Quantity, 4) != line.Quantity
                || line.UnitPrice < 0 || decimal.Round(line.UnitPrice, 2) != line.UnitPrice)
            {
                throw new RequestValidationException(nameof(request.Lines), "Each line needs a SKU, positive quantity (up to 4 decimals), and unit price (up to 2 decimals).");
            }
        }

        var date = request.AsOfDate ?? Today;
        var shopGstEnabled = shop.Setting?.GstEnabled == true;
        var mode = shop.Setting?.DefaultTaxMode ?? ShopReferenceData.TaxModeExclusive;
        var intraState = string.Equals(shop.State.Trim(), request.PlaceOfSupplyState.Trim(), StringComparison.OrdinalIgnoreCase);
        var skuIds = request.Lines.Select(x => x.ProductSkuId).Distinct().ToList();
        var skuData = (await gst.GetSkuTaxDataAsync(shopId, skuIds, ct)).ToDictionary(x => x.ProductSkuId);
        var rates = shopGstEnabled ? await gst.GetRatesAsync(shopId, ct) : [];

        var lineResponses = new List<GstCalculationLineResponse>(request.Lines.Count);
        foreach (var line in request.Lines)
        {
            if (!skuData.TryGetValue(line.ProductSkuId, out var item))
            {
                throw new ResourceNotFoundException($"Product SKU '{line.ProductSkuId}' not found.");
            }

            if (!item.IsActive)
            {
                throw new RequestValidationException(nameof(request.Lines), $"Product SKU '{line.ProductSkuId}' is inactive.");
            }

            var configuration = SelectConfiguration(item);
            if (shopGstEnabled && configuration is null)
            {
                throw new RequestValidationException(nameof(request.Lines), $"Product SKU '{line.ProductSkuId}' has no GST configuration.");
            }

            var applicableRate = configuration is null
                ? null
                : SelectApplicableRate(configuration, date, shopGstEnabled, rates);

            var isTaxExempt = configuration?.IsTaxExempt == true;
            var rate = !shopGstEnabled || isTaxExempt ? 0m : applicableRate!.RatePercentage;
            var calculation = GstCalculator.Calculate(
                line.ProductSkuId,
                line.Quantity,
                line.UnitPrice,
                rate,
                mode,
                intraState,
                isTaxExempt,
                configuration?.HsnSacCode,
                request.PlaceOfSupplyState.Trim(),
                applicableRate?.GstTaxRateId,
                applicableRate?.RateCode);
            lineResponses.Add(new GstCalculationLineResponse(
                line.ProductSkuId,
                line.Quantity,
                line.UnitPrice,
                calculation.TaxableAmount,
                rate,
                calculation.CgstAmount,
                calculation.SgstAmount,
                calculation.IgstAmount,
                calculation.TotalTaxAmount,
                calculation.FinalLineAmount,
                isTaxExempt,
                configuration?.HsnSacCode,
                calculation.Snapshot));
        }

        var summary = new GstCalculationSummary(
            Sum(lineResponses.Select(x => x.TaxableAmount)),
            Sum(lineResponses.Select(x => x.CgstAmount)),
            Sum(lineResponses.Select(x => x.SgstAmount)),
            Sum(lineResponses.Select(x => x.IgstAmount)),
            Sum(lineResponses.Select(x => x.TotalTaxAmount)),
            Sum(lineResponses.Select(x => x.FinalLineAmount)));
        return new GstCalculationResponse(shopId, date, mode, request.PlaceOfSupplyState.Trim(), lineResponses, summary);
    }

    private async Task EnsureNoRateOverlapAsync(
        Guid shopId, string code, DateOnly from, DateOnly? to, Guid? excludedId, CancellationToken ct)
    {
        var rates = await gst.GetRatesAsync(shopId, ct);
        if (rates.Any(rate => rate.GstTaxRateId != excludedId
            && rate.RateCode == code
            && from <= (rate.EffectiveTo ?? DateOnly.MaxValue)
            && rate.EffectiveFrom <= (to ?? DateOnly.MaxValue)))
        {
            throw new RequestValidationException(nameof(from), "Effective dates cannot overlap another version of this GST rate code.");
        }
    }

    private static void ValidateRate(string code, string name, decimal percentage, DateOnly from, DateOnly? to)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(code) || code.Trim().Length > 30
            || code.Trim().Any(character => !char.IsAsciiLetterOrDigit(character) && character is not '_' and not '-'))
        {
            errors[nameof(code)] = ["Use 1-30 letters, digits, underscores or hyphens."];
        }

        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100)
        {
            errors[nameof(name)] = ["Enter a rate name of at most 100 characters."];
        }

        if (percentage is < 0 or > 100 || decimal.Round(percentage, 2) != percentage)
        {
            errors[nameof(percentage)] = ["Rate must be between 0 and 100 with at most 2 decimal places."];
        }

        if (to is DateOnly end && end < from)
        {
            errors[nameof(to)] = ["End date must be on or after the start date."];
        }

        if (from == DateOnly.MinValue)
        {
            errors[nameof(from)] = ["Enter a valid effective start date."];
        }

        if (errors.Count > 0) throw new RequestValidationException(errors);
    }

    private static GstTaxRate? SelectApplicableRate(
        ProductTaxConfiguration configuration,
        DateOnly date,
        bool gstEnabled,
        IReadOnlyCollection<GstTaxRate> rates)
    {
        if (!gstEnabled || configuration.IsTaxExempt) return null;
        var applicable = GstTaxRateSelector.SelectApplicableRate(rates, configuration.GstTaxRate?.RateCode, date);
        if (applicable is null)
        {
            throw new RequestValidationException(nameof(date), "The configured GST rate is not effective on the calculation date.");
        }

        return applicable;
    }

    private static ProductTaxConfiguration? SelectConfiguration(GstSkuData sku) =>
        sku.TaxConfigurations.SingleOrDefault(x => x.ProductSkuId == sku.ProductSkuId)
        ?? sku.TaxConfigurations.SingleOrDefault(x => x.ProductSkuId is null);

    private async Task<Shop> RequireShopAsync(Guid shopId, CancellationToken ct) =>
        await gst.GetShopAsync(shopId, ct) ?? throw new ResourceNotFoundException("Shop not found.");

    private async Task<GstTaxRate> FindRateAsync(Guid shopId, Guid rateId, CancellationToken ct) =>
        await gst.GetRateAsync(shopId, rateId, ct) ?? throw new ResourceNotFoundException("GST tax rate not found.");

    private async Task RequireAnyAsync(CancellationToken ct, params string[] permissions)
    {
        foreach (var permission in permissions)
        {
            if (await guard.HasAsync(permission, ct)) return;
        }

        await guard.RequireAsync(permissions[0], ct);
    }

    private DateOnly Today => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
    private static decimal Round(decimal amount) => decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
    private static decimal Sum(IEnumerable<decimal> values) => Round(values.Sum());
}
