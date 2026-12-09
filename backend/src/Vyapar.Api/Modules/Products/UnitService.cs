using System.Text.RegularExpressions;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Products.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Application.Products;
using Vyapar.Domain.Entities.Products;
using static Vyapar.Api.Modules.Products.ProductCategoryService;
using Vyapar.Application.Caching;

namespace Vyapar.Api.Modules.Products;

/// <summary>
/// Measurement units and conversions. System units and conversions are shared and read-only; a business can add
/// its own units and conversions involving them. Conversions only connect units of the same category, and a
/// conversion that can already be derived is rejected, so stored factors never contradict each other.
/// </summary>
public sealed partial class UnitService(
    IUnitRepository units,
    IProductPackagingRepository packaging,
    UnitConversionService conversions,
    PermissionGuard guard,
    ITenantContext tenant,
    ITenantCache cache)
{
    private const decimal MaxFactor = 1_000_000_000m;

    public async Task<IReadOnlyList<UnitResponse>> ListAsync(string? category, bool includeInactive, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductsView, cancellationToken);
        var all = await cache.GetOrCreateAsync($"units:{includeInactive}", [CacheRegion.MasterData], perShop: false,
            async ct => (IReadOnlyList<UnitResponse>)(await units.ListUnitsAsync(includeInactive, ct)).Select(Map).ToList(), cancellationToken);
        return all.Where(x => category is null || string.Equals(x.UnitCategory, category.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
    }

    public async Task<UnitResponse> GetAsync(Guid unitId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductsView, cancellationToken);
        return Map(await FindAsync(unitId, cancellationToken));
    }

    public async Task<UnitResponse> CreateAsync(CreateUnitRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ProductUnitsManage, cancellationToken);
        var errors = new Dictionary<string, string[]>();
        var code = CatalogueText.Clean(request.UnitCode)?.ToLowerInvariant();
        if (code is null || !CodePattern().IsMatch(code))
        {
            Error(errors, nameof(request.UnitCode), "Use 1–20 lower-case letters, digits or '_', starting with a letter.");
        }

        var category = request.UnitCategory?.Trim().ToLowerInvariant();
        if (category is null || !UnitCategories.All.Contains(category))
        {
            Error(errors, nameof(request.UnitCategory), "Use weight, volume, count or length.");
        }

        var (name, symbol) = ValidateNames(request.UnitName, request.Symbol, errors);
        ThrowIfAny(errors);
        if (await units.UnitCodeExistsAsync(code!, null, cancellationToken))
        {
            throw new RequestValidationException(nameof(request.UnitCode), "A unit with this code already exists.");
        }

        var unit = new MeasurementUnit
        {
            TenantId = tenant.CurrentTenantId ?? throw new InvalidOperationException("Tenant context required."),
            UnitCode = code!,
            UnitName = name!,
            Symbol = symbol!,
            UnitCategory = category!,
            AllowsDecimal = request.AllowsDecimal,
            DisplayOrder = request.DisplayOrder,
        };
        units.AddUnit(unit);
        await units.SaveChangesAsync(cancellationToken);
        return Map(unit);
    }

    public async Task<UnitResponse> UpdateAsync(Guid unitId, UpdateUnitRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ProductUnitsManage, cancellationToken);
        var unit = await FindOwnAsync(unitId, cancellationToken);
        var errors = new Dictionary<string, string[]>();
        var (name, symbol) = ValidateNames(request.UnitName, request.Symbol, errors);
        ThrowIfAny(errors);
        if (unit.AllowsDecimal != request.AllowsDecimal && await units.IsUnitUsedAsync(unitId, cancellationToken))
        {
            throw new BusinessRuleViolationException("Decimal handling cannot change while products or packaging use this unit.", "unit_in_use");
        }

        unit.UnitName = name!;
        unit.Symbol = symbol!;
        unit.AllowsDecimal = request.AllowsDecimal;
        unit.DisplayOrder = request.DisplayOrder;
        unit.UpdatedAt = DateTimeOffset.UtcNow;
        await units.SaveChangesAsync(cancellationToken);
        return Map(unit);
    }

    /// <summary>Inactive units stay on existing products and packaging but cannot be chosen for new ones.</summary>
    public async Task<UnitResponse> SetActivationAsync(Guid unitId, bool isActive, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductUnitsManage, cancellationToken);
        var unit = await FindOwnAsync(unitId, cancellationToken);
        if (unit.IsActive != isActive)
        {
            unit.IsActive = isActive;
            unit.UpdatedAt = DateTimeOffset.UtcNow;
            await units.SaveChangesAsync(cancellationToken);
        }

        return Map(unit);
    }

    public async Task<IReadOnlyList<UnitConversionResponse>> ListConversionsAsync(string? category, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductsView, cancellationToken);
        var graph = await conversions.LoadGraphAsync(cancellationToken);
        return (await units.ListConversionsAsync(cancellationToken))
            .Where(x => category is null || string.Equals(x.UnitCategory, category.Trim(), StringComparison.OrdinalIgnoreCase))
            .Select(x => MapConversion(x, graph))
            .ToList();
    }

    public async Task<UnitConversionResponse> CreateConversionAsync(CreateUnitConversionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ProductUnitsManage, cancellationToken);
        var graph = await conversions.LoadGraphAsync(cancellationToken);
        var errors = new Dictionary<string, string[]>();
        var from = graph.Unit(request.FromUnitId);
        var to = graph.Unit(request.ToUnitId);
        if (from is null)
        {
            Error(errors, nameof(request.FromUnitId), "Select a valid unit.");
        }

        if (to is null)
        {
            Error(errors, nameof(request.ToUnitId), "Select a valid unit.");
        }

        if (request.Factor <= 0 || request.Factor > MaxFactor || request.Factor.Scale > UnitConversionGraph.FactorScale)
        {
            Error(errors, nameof(request.Factor), "Enter a factor greater than 0, up to 1,000,000,000, with at most 10 decimal places.");
        }

        ThrowIfAny(errors);
        if (from!.MeasurementUnitId == to!.MeasurementUnitId)
        {
            throw new RequestValidationException(nameof(request.ToUnitId), "Choose two different units.");
        }

        if (from.UnitCategory != to.UnitCategory)
        {
            throw new RequestValidationException(nameof(request.ToUnitId), $"{from.UnitName} ({from.UnitCategory}) cannot be converted to {to.UnitName} ({to.UnitCategory}).");
        }

        if (from.IsSystemUnit && to.IsSystemUnit)
        {
            throw new BusinessRuleViolationException("Conversions between built-in units are fixed. Add a conversion for one of your own units instead.", "system_units");
        }

        if (graph.Factor(from.MeasurementUnitId, to.MeasurementUnitId) is decimal existing)
        {
            throw new BusinessRuleViolationException(
                $"These units are already connected: 1 {from.Symbol} = {UnitConversionService.Format(existing)} {to.Symbol}.",
                "conversion_exists",
                new { factor = existing });
        }

        var conversion = new UnitConversion
        {
            TenantId = tenant.CurrentTenantId ?? throw new InvalidOperationException("Tenant context required."),
            FromUnitId = from.MeasurementUnitId,
            ToUnitId = to.MeasurementUnitId,
            UnitCategory = from.UnitCategory,
            Factor = request.Factor,
        };
        units.AddConversion(conversion);
        await units.SaveChangesAsync(cancellationToken);
        return MapConversion(conversion, graph);
    }

    /// <summary>Deletes one of the business's conversions unless packaging depends on it.</summary>
    public async Task DeleteConversionAsync(Guid conversionId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductUnitsManage, cancellationToken);
        var conversion = await units.GetConversionAsync(conversionId, cancellationToken) ?? throw new ResourceNotFoundException("Conversion not found.");
        if (conversion.IsSystemConversion)
        {
            throw new BusinessRuleViolationException("Built-in conversions cannot be deleted.", "system_conversion");
        }

        var remaining = new UnitConversionGraph(
            await units.ListUnitsAsync(includeInactive: true, cancellationToken),
            (await units.ListConversionsAsync(cancellationToken)).Where(x => x.UnitConversionId != conversionId));
        var dependent = (await packaging.ListAllAsync(cancellationToken)).Count(p => !ProductPackagingService.CanStillConvert(p, remaining));
        if (dependent > 0)
        {
            throw new BusinessRuleViolationException($"{dependent} packaging options rely on this conversion.", "conversion_in_use", new { packagingCount = dependent });
        }

        units.RemoveConversion(conversion);
        await units.SaveChangesAsync(cancellationToken);
    }

    public async Task<UnitConversionResult> ConvertAsync(decimal quantity, Guid fromUnitId, Guid toUnitId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductsView, cancellationToken);
        var graph = await conversions.LoadGraphAsync(cancellationToken);
        var from = graph.Unit(fromUnitId) ?? throw new RequestValidationException("fromUnitId", "Select a valid unit.");
        var to = graph.Unit(toUnitId) ?? throw new RequestValidationException("toUnitId", "Select a valid unit.");
        if (from.UnitCategory != to.UnitCategory)
        {
            throw new RequestValidationException("toUnitId", $"{from.UnitName} ({from.UnitCategory}) cannot be converted to {to.UnitName} ({to.UnitCategory}).");
        }

        var factor = graph.Factor(fromUnitId, toUnitId)
            ?? throw new BusinessRuleViolationException($"No conversion is defined between {from.UnitName} and {to.UnitName}.", "no_conversion");
        return new UnitConversionResult(quantity, UnitConversionService.Summary(from), Math.Round(quantity * factor, UnitConversionGraph.FactorScale), UnitConversionService.Summary(to), factor);
    }

    private async Task<MeasurementUnit> FindAsync(Guid unitId, CancellationToken cancellationToken) =>
        await units.GetUnitAsync(unitId, cancellationToken) ?? throw new ResourceNotFoundException("Unit not found.");

    private async Task<MeasurementUnit> FindOwnAsync(Guid unitId, CancellationToken cancellationToken)
    {
        var unit = await FindAsync(unitId, cancellationToken);
        return unit.IsSystemUnit
            ? throw new BusinessRuleViolationException("Built-in units cannot be changed.", "system_unit")
            : unit;
    }

    private static (string? Name, string? Symbol) ValidateNames(string? nameValue, string? symbolValue, Dictionary<string, string[]> errors)
    {
        var name = CatalogueText.Clean(nameValue);
        var symbol = CatalogueText.Clean(symbolValue);
        if (name is null || name.Length > 50)
        {
            Error(errors, nameof(CreateUnitRequest.UnitName), "Enter a name of at most 50 characters.");
        }

        if (symbol is null || symbol.Length > 20)
        {
            Error(errors, nameof(CreateUnitRequest.Symbol), "Enter a symbol of at most 20 characters.");
        }

        return (name, symbol);
    }

    private static UnitResponse Map(MeasurementUnit u) =>
        new(u.MeasurementUnitId, u.UnitCode, u.UnitName, u.Symbol, u.UnitCategory, u.AllowsDecimal, u.IsSystemUnit, u.DisplayOrder, u.IsActive);

    private static UnitConversionResponse MapConversion(UnitConversion c, UnitConversionGraph graph)
    {
        var from = graph.Unit(c.FromUnitId)!;
        var to = graph.Unit(c.ToUnitId)!;
        return new UnitConversionResponse(c.UnitConversionId, UnitConversionService.Summary(from), UnitConversionService.Summary(to), c.UnitCategory, c.Factor, c.IsSystemConversion,
            $"1 {from.Symbol} = {UnitConversionService.Format(c.Factor)} {to.Symbol}");
    }

    [GeneratedRegex("^[a-z][a-z0-9_]{0,19}$")]
    private static partial Regex CodePattern();
}
