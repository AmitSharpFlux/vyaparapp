using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Products.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Products;
using Vyapar.Domain.Entities.Products;
using static Vyapar.Api.Modules.Products.ProductCategoryService;

namespace Vyapar.Api.Modules.Products;

/// <summary>
/// How products are sold: loose by measured quantity, or in fixed packs (of a unit, or of inner packs). Each
/// option's content is stored in the product's base unit, derived from the unit conversion data. Once SKUs use an
/// option, its definition (type, units, quantities) is locked so existing SKUs never change meaning.
/// </summary>
public sealed class ProductPackagingService(
    IProductPackagingRepository packaging,
    IProductVariantRepository variants,
    IUnitRepository units,
    ProductService products,
    UnitConversionService conversions,
    PermissionGuard guard)
{
    private const decimal MaxQuantity = 1_000_000m;
    private const int QuantityScale = 4;

    public async Task<IReadOnlyList<ProductPackagingResponse>> ListAsync(Guid productId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductSkusView, cancellationToken);
        var product = await products.FindAsync(productId, cancellationToken);
        return (await packaging.ListAsync(productId, cancellationToken)).Select(p => Map(p, product)).ToList();
    }

    public async Task<ProductPackagingResponse> GetAsync(Guid packagingOptionId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductSkusView, cancellationToken);
        var option = await FindAsync(packagingOptionId, cancellationToken);
        return Map(option, await products.FindAsync(option.ProductId, cancellationToken));
    }

    public async Task<ProductPackagingResponse> CreateAsync(Guid productId, ProductPackagingRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ProductPackagingManage, cancellationToken);
        var product = await products.FindAsync(productId, cancellationToken);
        var option = new ProductPackagingOption { TenantId = product.TenantId, ProductId = productId, PackagingType = string.Empty, PackagingName = string.Empty };
        await ApplyDefinitionAsync(product, option, request, cancellationToken);
        option.DisplayOrder = request.DisplayOrder;
        packaging.Add(option);
        await packaging.SaveChangesAsync(cancellationToken);
        return Map(await FindAsync(option.ProductPackagingOptionId, cancellationToken), product);
    }

    /// <summary>Name and order can always change; the definition only while no SKU or other pack uses the option.</summary>
    public async Task<ProductPackagingResponse> UpdateAsync(Guid packagingOptionId, ProductPackagingRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ProductPackagingManage, cancellationToken);
        var option = await FindAsync(packagingOptionId, cancellationToken);
        var product = await products.FindAsync(option.ProductId, cancellationToken);
        if (DefinitionChanged(option, request))
        {
            var skuCount = await packaging.CountSkusUsingAsync(packagingOptionId, cancellationToken);
            if (skuCount > 0 || await packaging.IsUsedAsInnerAsync(packagingOptionId, cancellationToken))
            {
                throw new BusinessRuleViolationException(
                    "This packaging is used by SKUs or other packs, so its contents cannot change. Create a new packaging option instead.",
                    "packaging_in_use",
                    new { skuCount });
            }
        }

        await ApplyDefinitionAsync(product, option, request, cancellationToken);
        option.DisplayOrder = request.DisplayOrder;
        option.UpdatedAt = DateTimeOffset.UtcNow;
        await packaging.SaveChangesAsync(cancellationToken);
        return Map(await FindAsync(packagingOptionId, cancellationToken), product);
    }

    /// <summary>Inactive options keep their SKUs, but those SKUs are no longer offered for selection.</summary>
    public async Task<ProductPackagingResponse> SetActivationAsync(Guid packagingOptionId, bool isActive, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductPackagingManage, cancellationToken);
        var option = await FindAsync(packagingOptionId, cancellationToken);
        if (option.IsActive != isActive)
        {
            option.IsActive = isActive;
            option.UpdatedAt = DateTimeOffset.UtcNow;
            await packaging.SaveChangesAsync(cancellationToken);
        }

        return Map(option, await products.FindAsync(option.ProductId, cancellationToken));
    }

    public async Task DeleteAsync(Guid packagingOptionId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductPackagingManage, cancellationToken);
        var option = await FindAsync(packagingOptionId, cancellationToken);
        var skuCount = await packaging.CountSkusUsingAsync(packagingOptionId, cancellationToken);
        if (skuCount > 0 || await packaging.IsUsedAsInnerAsync(packagingOptionId, cancellationToken))
        {
            throw new BusinessRuleViolationException("This packaging is used by SKUs or other packs. Deactivate it instead.", "packaging_in_use", new { skuCount });
        }

        packaging.Remove(option);
        await packaging.SaveChangesAsync(cancellationToken);
    }

    internal async Task<ProductPackagingOption> FindAsync(Guid packagingOptionId, CancellationToken cancellationToken) =>
        await packaging.GetAsync(packagingOptionId, cancellationToken) ?? throw new ResourceNotFoundException("Packaging option not found.");

    /// <summary>
    /// Checks an order quantity (in selling units) against the SKU's packaging rules: whole packs for fixed
    /// packaging; for loose sales, decimals only where the unit allows them and in multiples of the step; within
    /// the SKU's minimum and maximum.
    /// </summary>
    public static IReadOnlyList<string> QuantityErrors(ProductSku sku, decimal quantity)
    {
        ArgumentNullException.ThrowIfNull(sku);
        var option = sku.PackagingOption;
        var unit = option.SellingUnit;
        var errors = new List<string>();
        if (quantity <= 0)
        {
            return ["Enter a quantity greater than zero."];
        }

        if (decimal.Round(quantity, QuantityScale) != quantity)
        {
            errors.Add($"Use at most {QuantityScale} decimal places.");
        }
        else if (!option.IsLoose && quantity != decimal.Truncate(quantity))
        {
            errors.Add($"{option.PackagingName} is sold in whole packs.");
        }
        else if (option.IsLoose && !unit.AllowsDecimal && quantity != decimal.Truncate(quantity))
        {
            errors.Add($"{unit.UnitName} quantities must be whole numbers.");
        }
        else if (option.IsLoose && option.QuantityStep is decimal step && quantity % step != 0)
        {
            errors.Add($"Sold in steps of {UnitConversionService.Format(step)} {unit.Symbol}.");
        }

        if (quantity < sku.MinOrderQuantity)
        {
            errors.Add($"The minimum order is {UnitConversionService.Format(sku.MinOrderQuantity)} {unit.Symbol}.");
        }

        if (sku.MaxOrderQuantity is decimal max && quantity > max)
        {
            errors.Add($"The maximum order is {UnitConversionService.Format(max)} {unit.Symbol}.");
        }

        return errors;
    }

    /// <summary>True if the option's content can still be expressed in its product's base unit with the given conversions.</summary>
    internal static bool CanStillConvert(ProductPackagingOption option, UnitConversionGraph graph)
    {
        ArgumentNullException.ThrowIfNull(option);
        if (option.Product?.BaseUnitId is not Guid target)
        {
            return true;
        }

        return option.IsLoose
            ? graph.Factor(option.SellingUnitId, target) is not null
            : option.PackUnitId is not Guid packUnit || graph.Factor(packUnit, target) is not null;
    }

    private async Task ApplyDefinitionAsync(Product product, ProductPackagingOption option, ProductPackagingRequest request, CancellationToken cancellationToken)
    {
        if (product.BaseUnitId is not Guid baseUnitId || product.BaseUnit is null)
        {
            throw new BusinessRuleViolationException("Set the product's base unit (e.g. kg, L, pcs) before adding packaging.", "base_unit_required");
        }

        var graph = await conversions.LoadGraphAsync(cancellationToken);
        var errors = new Dictionary<string, string[]>();
        var type = request.PackagingType?.Trim().ToLowerInvariant();
        if (type is null || !PackagingTypes.All.Contains(type))
        {
            Error(errors, nameof(request.PackagingType), "Use 'loose' or 'fixed'.");
            ThrowIfAny(errors);
        }

        if (request.ProductVariantId is Guid variantId)
        {
            var variant = await variants.GetAsync(variantId, cancellationToken);
            if (variant is null || variant.ProductId != product.ProductId)
            {
                Error(errors, nameof(request.ProductVariantId), "Select a variant of this product.");
            }
        }

        var sellingUnit = ActiveUnit(graph, request.SellingUnitId, option.SellingUnitId, nameof(request.SellingUnitId), errors);
        decimal baseQuantity = 0;
        ProductPackagingOption? inner = null;
        MeasurementUnit? packUnit = null;
        decimal? step = null;
        if (type == PackagingTypes.Loose)
        {
            if (request.PackQuantity is not null || request.PackUnitId is not null || request.InnerPackagingOptionId is not null)
            {
                Error(errors, nameof(request.PackQuantity), "Loose sales have no pack contents.");
            }

            if (sellingUnit is not null)
            {
                if (graph.Factor(sellingUnit.MeasurementUnitId, baseUnitId) is decimal factor)
                {
                    baseQuantity = factor;
                }
                else
                {
                    Error(errors, nameof(request.SellingUnitId), $"{sellingUnit.UnitName} cannot be converted to the product's base unit ({product.BaseUnit.UnitName}).");
                }

                step = request.QuantityStep ?? (sellingUnit.AllowsDecimal ? 0.001m : 1m);
                if (step <= 0 || step > MaxQuantity || decimal.Round(step.Value, QuantityScale) != step)
                {
                    Error(errors, nameof(request.QuantityStep), $"Enter a step greater than 0 with at most {QuantityScale} decimal places.");
                }
                else if (!sellingUnit.AllowsDecimal && step != decimal.Truncate(step.Value))
                {
                    Error(errors, nameof(request.QuantityStep), $"{sellingUnit.UnitName} is sold in whole numbers, so the step must be a whole number.");
                }
            }
        }
        else
        {
            if (request.QuantityStep is not null)
            {
                Error(errors, nameof(request.QuantityStep), "Fixed packs are sold in whole packs; a step does not apply.");
            }

            var quantity = request.PackQuantity;
            if (quantity is null || quantity <= 0 || quantity > MaxQuantity || decimal.Round(quantity.Value, QuantityScale) != quantity)
            {
                Error(errors, nameof(request.PackQuantity), $"Enter the pack contents: greater than 0, at most {QuantityScale} decimal places.");
            }

            if ((request.PackUnitId is null) == (request.InnerPackagingOptionId is null))
            {
                Error(errors, nameof(request.PackUnitId), "Choose either the unit of the contents (kg, L, pcs) or an inner pack.");
            }
            else if (request.PackUnitId is Guid packUnitId)
            {
                packUnit = ActiveUnit(graph, packUnitId, option.PackUnitId, nameof(request.PackUnitId), errors);
                if (packUnit is not null && quantity is > 0)
                {
                    if (!packUnit.AllowsDecimal && quantity != decimal.Truncate(quantity.Value))
                    {
                        Error(errors, nameof(request.PackQuantity), $"{packUnit.UnitName} quantities must be whole numbers.");
                    }

                    if (graph.Factor(packUnit.MeasurementUnitId, baseUnitId) is decimal factor)
                    {
                        baseQuantity = quantity.Value * factor;
                    }
                    else
                    {
                        Error(errors, nameof(request.PackUnitId), $"{packUnit.UnitName} cannot be converted to the product's base unit ({product.BaseUnit.UnitName}).");
                    }
                }
            }
            else if (request.InnerPackagingOptionId is Guid innerId)
            {
                inner = innerId == option.ProductPackagingOptionId ? null : await packaging.GetAsync(innerId, cancellationToken);
                if (inner is null || inner.ProductId != product.ProductId)
                {
                    Error(errors, nameof(request.InnerPackagingOptionId), "Choose another packaging option of this product.");
                }
                else if (inner.IsLoose)
                {
                    Error(errors, nameof(request.InnerPackagingOptionId), "An inner pack must be a fixed pack.");
                }
                else if (!inner.IsActive && option.InnerPackagingOptionId != innerId)
                {
                    Error(errors, nameof(request.InnerPackagingOptionId), "The inner pack is inactive.");
                }
                else if (inner.ProductVariantId is Guid innerVariant && innerVariant != request.ProductVariantId)
                {
                    Error(errors, nameof(request.InnerPackagingOptionId), "The inner pack belongs to a different variant.");
                }
                else if (quantity is > 0)
                {
                    if (quantity != decimal.Truncate(quantity.Value))
                    {
                        Error(errors, nameof(request.PackQuantity), "Enter a whole number of inner packs.");
                    }

                    baseQuantity = quantity.Value * inner.BaseQuantity;
                }
            }
        }

        ThrowIfAny(errors);
        var name = CatalogueText.Clean(request.PackagingName) ?? DefaultName(type!, sellingUnit!, request.PackQuantity, packUnit, inner);
        if (name.Length > 100)
        {
            throw new RequestValidationException(nameof(request.PackagingName), "Name must be at most 100 characters.");
        }

        var siblings = await packaging.ListAsync(product.ProductId, cancellationToken);
        if (siblings.Any(s => s.ProductPackagingOptionId != option.ProductPackagingOptionId && s.ProductVariantId == request.ProductVariantId
            && string.Equals(s.PackagingName, name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new RequestValidationException(nameof(request.PackagingName), $"A packaging option named '{name}' already exists.");
        }

        option.PackagingType = type!;
        option.PackagingName = name;
        option.ProductVariantId = request.ProductVariantId;
        // Units from the conversion graph are untracked copies; attach the tracked instances instead.
        option.SellingUnitId = sellingUnit!.MeasurementUnitId;
        option.SellingUnit = (await units.GetUnitAsync(sellingUnit.MeasurementUnitId, cancellationToken))!;
        option.PackQuantity = type == PackagingTypes.Fixed ? request.PackQuantity : null;
        option.PackUnitId = packUnit?.MeasurementUnitId;
        option.PackUnit = packUnit is null ? null : await units.GetUnitAsync(packUnit.MeasurementUnitId, cancellationToken);
        option.InnerPackagingOptionId = inner?.ProductPackagingOptionId;
        option.InnerPackagingOption = inner;
        option.QuantityStep = step;
        option.BaseQuantity = Math.Round(baseQuantity, UnitConversionGraph.FactorScale);
    }

    private static MeasurementUnit? ActiveUnit(UnitConversionGraph graph, Guid unitId, Guid? currentUnitId, string field, Dictionary<string, string[]> errors)
    {
        var unit = graph.Unit(unitId);
        if (unit is null)
        {
            Error(errors, field, "Select a valid unit.");
            return null;
        }

        if (!unit.IsActive && unitId != currentUnitId)
        {
            Error(errors, field, $"The unit {unit.UnitName} is inactive.");
            return null;
        }

        return unit;
    }

    private static bool DefinitionChanged(ProductPackagingOption o, ProductPackagingRequest r) =>
        !string.Equals(o.PackagingType, r.PackagingType?.Trim(), StringComparison.OrdinalIgnoreCase)
        || o.ProductVariantId != r.ProductVariantId
        || o.SellingUnitId != r.SellingUnitId
        || o.PackQuantity != r.PackQuantity
        || o.PackUnitId != r.PackUnitId
        || o.InnerPackagingOptionId != r.InnerPackagingOptionId
        || (r.QuantityStep is not null && o.QuantityStep != r.QuantityStep);

    private static string DefaultName(string type, MeasurementUnit selling, decimal? quantity, MeasurementUnit? packUnit, ProductPackagingOption? inner) =>
        type == PackagingTypes.Loose
            ? $"Loose ({selling.Symbol})"
            : inner is not null
                ? $"{selling.UnitName} of {UnitConversionService.Format(quantity!.Value)} × {inner.PackagingName}"
                : $"{UnitConversionService.Format(quantity!.Value)} {packUnit!.Symbol} {selling.UnitName.ToLowerInvariant()}";

    /// <summary>"1 bag = 25 kg", "1 box = 12 × 1 L bottle (12 L)", "Loose, sold by kg (steps of 0.25 kg)".</summary>
    internal static string Describe(ProductPackagingOption o, MeasurementUnit baseUnit)
    {
        var total = $"{UnitConversionService.Format(o.BaseQuantity)} {baseUnit.Symbol}";
        if (o.IsLoose)
        {
            var step = o.QuantityStep is decimal s ? $" in steps of {UnitConversionService.Format(s)} {o.SellingUnit.Symbol}" : string.Empty;
            var conversion = o.SellingUnitId == baseUnit.MeasurementUnitId ? string.Empty : $"; 1 {o.SellingUnit.Symbol} = {total}";
            return $"Loose, sold by {o.SellingUnit.Symbol}{step}{conversion}";
        }

        if (o.InnerPackagingOption is { } inner)
        {
            return $"1 {o.SellingUnit.Symbol} = {UnitConversionService.Format(o.PackQuantity!.Value)} × {inner.PackagingName} ({total})";
        }

        var contents = $"{UnitConversionService.Format(o.PackQuantity!.Value)} {o.PackUnit!.Symbol}";
        return o.PackUnitId == baseUnit.MeasurementUnitId ? $"1 {o.SellingUnit.Symbol} = {contents}" : $"1 {o.SellingUnit.Symbol} = {contents} ({total})";
    }

    internal static ProductPackagingResponse Map(ProductPackagingOption o, Product product) => new(
        o.ProductPackagingOptionId,
        o.ProductId,
        o.ProductVariantId,
        o.PackagingType,
        o.PackagingName,
        UnitConversionService.Summary(o.SellingUnit),
        o.PackQuantity,
        o.PackUnit is null ? null : UnitConversionService.Summary(o.PackUnit),
        o.InnerPackagingOptionId,
        o.InnerPackagingOption?.PackagingName,
        o.QuantityStep,
        o.BaseQuantity,
        UnitConversionService.Summary(product.BaseUnit!),
        o.IsLoose && o.SellingUnit.AllowsDecimal,
        Describe(o, product.BaseUnit!),
        o.DisplayOrder,
        o.IsActive,
        o.CreatedAt,
        o.UpdatedAt);
}
