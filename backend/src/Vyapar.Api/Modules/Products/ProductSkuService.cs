using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Vyapar.Api.Configuration;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Products.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Application.Common.Models;
using Vyapar.Application.Products;
using Vyapar.Domain.Entities.Products;
using static Vyapar.Api.Modules.Products.ProductCategoryService;
using Vyapar.Application.Caching;

namespace Vyapar.Api.Modules.Products;

/// <summary>
/// SKUs: one per product + variant + packaging combination, with codes and barcodes unique in the business.
/// Duplicates are rejected, never overwritten. Codes are entered or generated from product, variant and
/// packaging (e.g. RICE-BASMATI-5KG).
/// </summary>
public sealed partial class ProductSkuService(
    IProductSkuRepository skus,
    IProductVariantRepository variants,
    IProductPackagingRepository packaging,
    ProductService products,
    PermissionGuard guard,
    ITenantContext tenant,
    IOptions<ProductCatalogueOptions> options,
    ITenantCache cache)
{
    public async Task<IReadOnlyList<ProductSkuResponse>> ListForProductAsync(Guid productId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductSkusView, cancellationToken);
        await products.FindAsync(productId, cancellationToken);
        return (await skus.ListForProductAsync(productId, cancellationToken)).Select(Map).ToList();
    }

    public async Task<PagedResult<ProductSkuResponse>> SearchAsync(ProductSkuSearchRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ProductSkusView, cancellationToken);
        var (items, total) = await skus.SearchAsync(
            new ProductSkuSearchCriteria(CatalogueText.Clean(request.Search), request.ProductId, request.ProductVariantId, request.IsActive, request.Page, request.PageSize),
            cancellationToken);
        return new PagedResult<ProductSkuResponse>(items.Select(Map).ToList(), request.Page, request.PageSize, total);
    }

    public async Task<ProductSkuResponse> GetAsync(Guid skuId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductSkusView, cancellationToken);
        return await cache.GetOrCreateAsync($"sku:{skuId:N}", [CacheRegion.Catalogue], perShop: false,
            async ct => Map(await FindAsync(skuId, ct)), cancellationToken);
    }

    /// <summary>Exact lookup by SKU code or barcode (e.g. a barcode scan), including inactive SKUs.</summary>
    public async Task<ProductSkuResponse> LookupAsync(string code, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductSkusView, cancellationToken);
        var term = CatalogueText.Clean(code) ?? throw new RequestValidationException("code", "Enter an SKU code or barcode.");
        var found = await skus.FindExactAsync(term, includeInactive: true, cancellationToken);
        return found.Count switch
        {
            0 => throw new ResourceNotFoundException("No SKU has this code or barcode."),
            1 => Map(found[0]),
            _ => throw new BusinessRuleViolationException("This value is an SKU code of one item and the barcode of another. Search by name instead.", "ambiguous_lookup"),
        };
    }

    public async Task<ProductSkuResponse> CreateAsync(Guid productId, CreateProductSkuRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var created = await CreateManyAsync(productId, [request], fieldPrefix: null, cancellationToken);
        return created[0];
    }

    /// <summary>Creates several SKUs for one product; all or nothing.</summary>
    public Task<IReadOnlyList<ProductSkuResponse>> BulkCreateAsync(Guid productId, BulkCreateProductSkusRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Items.Count is 0 || request.Items.Count > options.Value.MaxSkusPerBulkRequest)
        {
            throw new RequestValidationException(nameof(request.Items), $"Send between 1 and {options.Value.MaxSkusPerBulkRequest} SKUs.");
        }

        return CreateManyAsync(productId, request.Items, nameof(request.Items), cancellationToken);
    }

    public async Task<ProductSkuResponse> UpdateAsync(Guid skuId, UpdateProductSkuRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ProductSkusManage, cancellationToken);
        var sku = await FindAsync(skuId, cancellationToken);
        var errors = new Dictionary<string, string[]>();
        var code = ValidateCode(request.SkuCode, nameof(request.SkuCode), errors);
        var barcode = ValidateBarcode(request.Barcode, nameof(request.Barcode), errors);
        ValidateOrderLimits(sku.PackagingOption, request.MinOrderQuantity, request.MaxOrderQuantity, string.Empty, errors);
        ThrowIfAny(errors);
        if (code is null)
        {
            throw new RequestValidationException(nameof(request.SkuCode), "SKU code is required.");
        }

        if (code != sku.SkuCode && await skus.CodeExistsAsync(code, skuId, cancellationToken))
        {
            Error(errors, nameof(request.SkuCode), $"The SKU code {code} is already used. Existing SKUs are never overwritten.");
        }

        if (barcode is not null && barcode != sku.Barcode && await skus.BarcodeInUseAsync(barcode, skuId, cancellationToken))
        {
            Error(errors, nameof(request.Barcode), "This barcode is already used by another SKU or product.");
        }

        ThrowIfAny(errors);
        sku.SkuCode = code;
        sku.Barcode = barcode;
        sku.MinOrderQuantity = request.MinOrderQuantity;
        sku.MaxOrderQuantity = request.MaxOrderQuantity;
        sku.UpdatedAt = DateTimeOffset.UtcNow;
        await skus.SaveChangesAsync(cancellationToken);
        return Map(sku);
    }

    public async Task<ProductSkuResponse> SetActivationAsync(Guid skuId, bool isActive, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductSkusManage, cancellationToken);
        var sku = await FindAsync(skuId, cancellationToken);
        if (isActive && !sku.IsActive)
        {
            if (!sku.Product.IsActive || sku.Variant is { IsActive: false } || !sku.PackagingOption.IsActive)
            {
                throw new BusinessRuleViolationException("Activate the product, variant and packaging first.", "parent_inactive");
            }
        }

        if (sku.IsActive != isActive)
        {
            sku.IsActive = isActive;
            sku.UpdatedAt = DateTimeOffset.UtcNow;
            await skus.SaveChangesAsync(cancellationToken);
        }

        return Map(sku);
    }

    /// <summary>Suggests a free code for a combination (not reserved; creation re-checks uniqueness).</summary>
    public async Task<GeneratedSkuCodeResponse> GenerateCodeAsync(Guid productId, GenerateSkuCodeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ProductSkusManage, cancellationToken);
        var product = await products.FindAsync(productId, cancellationToken);
        var errors = new Dictionary<string, string[]>();
        var (variant, option) = await ResolveCombinationAsync(product, request.ProductVariantId, request.ProductPackagingOptionId, string.Empty, errors, cancellationToken);
        ThrowIfAny(errors);
        return new GeneratedSkuCodeResponse(await GenerateCodeAsync(product, variant, option!, new HashSet<string>(StringComparer.Ordinal), cancellationToken));
    }

    public async Task<QuantityCheckResponse> CheckQuantityAsync(Guid skuId, decimal quantity, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductSkusView, cancellationToken);
        var sku = await FindAsync(skuId, cancellationToken);
        var errors = ProductPackagingService.QuantityErrors(sku, quantity);
        var baseQuantity = errors.Count == 0 ? Math.Round(quantity * sku.PackagingOption.BaseQuantity, UnitConversionGraph.FactorScale) : 0;
        return new QuantityCheckResponse(errors.Count == 0, quantity, baseQuantity, UnitConversionService.Summary(sku.Product.BaseUnit!), errors);
    }

    internal async Task<ProductSku> FindAsync(Guid skuId, CancellationToken cancellationToken) =>
        await skus.GetAsync(skuId, cancellationToken) ?? throw new ResourceNotFoundException("SKU not found.");

    private async Task<IReadOnlyList<ProductSkuResponse>> CreateManyAsync(Guid productId, IReadOnlyList<CreateProductSkuRequest> requests, string? fieldPrefix, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductSkusManage, cancellationToken);
        var product = await products.FindAsync(productId, cancellationToken);
        if (!product.IsActive)
        {
            throw new BusinessRuleViolationException("The product is inactive. Activate it before adding SKUs.", "product_inactive");
        }

        var errors = new Dictionary<string, string[]>();
        var batchCodes = new HashSet<string>(StringComparer.Ordinal);
        var batchBarcodes = new HashSet<string>(StringComparer.Ordinal);
        var batchCombinations = new HashSet<(Guid?, Guid)>();
        var pending = new List<ProductSku>();
        for (var i = 0; i < requests.Count; i++)
        {
            var request = requests[i];
            var field = fieldPrefix is null ? string.Empty : $"{fieldPrefix}[{i}].";
            var before = errors.Count;
            var (variant, option) = await ResolveCombinationAsync(product, request.ProductVariantId, request.ProductPackagingOptionId, field, errors, cancellationToken);
            var code = ValidateCode(request.SkuCode, $"{field}{nameof(request.SkuCode)}", errors);
            var barcode = ValidateBarcode(request.Barcode, $"{field}{nameof(request.Barcode)}", errors);
            if (option is null || errors.Count > before)
            {
                continue;
            }

            var min = request.MinOrderQuantity ?? (option.IsLoose ? option.QuantityStep ?? 1 : 1);
            ValidateOrderLimits(option, min, request.MaxOrderQuantity, field, errors);
            if (!batchCombinations.Add((variant?.ProductVariantId, option.ProductPackagingOptionId))
                || await skus.CombinationExistsAsync(productId, variant?.ProductVariantId, option.ProductPackagingOptionId, cancellationToken))
            {
                Error(errors, $"{field}{nameof(request.ProductPackagingOptionId)}", $"An SKU for {Label(variant, option)} already exists.");
            }

            code ??= await GenerateCodeAsync(product, variant, option, batchCodes, cancellationToken);
            if (!batchCodes.Add(code) || await skus.CodeExistsAsync(code, null, cancellationToken))
            {
                Error(errors, $"{field}{nameof(request.SkuCode)}", $"The SKU code {code} is already used. Existing SKUs are never overwritten.");
            }

            if (barcode is not null && (!batchBarcodes.Add(barcode) || await skus.BarcodeInUseAsync(barcode, null, cancellationToken)))
            {
                Error(errors, $"{field}{nameof(request.Barcode)}", "This barcode is already used by another SKU or product.");
            }

            pending.Add(new ProductSku
            {
                TenantId = product.TenantId,
                ProductId = productId,
                ProductVariantId = variant?.ProductVariantId,
                ProductPackagingOptionId = option.ProductPackagingOptionId,
                SkuCode = code,
                Barcode = barcode,
                MinOrderQuantity = min,
                MaxOrderQuantity = request.MaxOrderQuantity,
                CreatedByUserId = tenant.CurrentUserId,
            });
        }

        ThrowIfAny(errors);
        foreach (var sku in pending)
        {
            skus.Add(sku);
        }

        await skus.SaveChangesAsync(cancellationToken);
        var created = new List<ProductSkuResponse>();
        foreach (var sku in pending)
        {
            created.Add(Map(await FindAsync(sku.ProductSkuId, cancellationToken)));
        }

        return created;
    }

    private async Task<(ProductVariant? Variant, ProductPackagingOption? Option)> ResolveCombinationAsync(
        Product product, Guid? variantId, Guid packagingOptionId, string field, Dictionary<string, string[]> errors, CancellationToken cancellationToken)
    {
        ProductVariant? variant = null;
        if (variantId is Guid id)
        {
            variant = await variants.GetAsync(id, cancellationToken);
            if (variant is null || variant.ProductId != product.ProductId)
            {
                Error(errors, $"{field}ProductVariantId", "Select a variant of this product.");
                variant = null;
            }
            else if (!variant.IsActive)
            {
                Error(errors, $"{field}ProductVariantId", $"The variant {variant.VariantName} is inactive.");
            }
        }
        else if (await variants.CountAsync(product.ProductId, activeOnly: true, cancellationToken) > 0)
        {
            // Never guess: a product with variants needs the exact variant for each SKU.
            Error(errors, $"{field}ProductVariantId", "This product has variants. Choose the variant for this SKU.");
        }

        var option = await packaging.GetAsync(packagingOptionId, cancellationToken);
        if (option is null || option.ProductId != product.ProductId)
        {
            Error(errors, $"{field}ProductPackagingOptionId", "Select a packaging option of this product.");
            return (variant, null);
        }

        if (!option.IsActive)
        {
            Error(errors, $"{field}ProductPackagingOptionId", $"The packaging {option.PackagingName} is inactive.");
        }

        if (option.ProductVariantId is Guid optionVariant && optionVariant != variantId)
        {
            Error(errors, $"{field}ProductPackagingOptionId", $"The packaging {option.PackagingName} belongs to another variant.");
        }

        return (variant, option);
    }

    private static void ValidateOrderLimits(ProductPackagingOption option, decimal min, decimal? max, string field, Dictionary<string, string[]> errors)
    {
        // Order limits follow the same quantity rules as orders themselves.
        var probe = new ProductSku { SkuCode = "-", PackagingOption = option, MinOrderQuantity = decimal.MinValue / 2, MaxOrderQuantity = null };
        foreach (var message in ProductPackagingService.QuantityErrors(probe, min))
        {
            Error(errors, $"{field}MinOrderQuantity", message);
        }

        if (max is decimal m)
        {
            if (m < min)
            {
                Error(errors, $"{field}MaxOrderQuantity", "The maximum must not be less than the minimum.");
            }
            else
            {
                foreach (var message in ProductPackagingService.QuantityErrors(probe, m))
                {
                    Error(errors, $"{field}MaxOrderQuantity", message);
                }
            }
        }
    }

    /// <summary>{PRODUCT}-{VARIANT}-{PACK}, e.g. RICE-BASMATI-5KG, BASMATI-LOOSE-KG, OIL-BOX12; -2, -3… when taken.</summary>
    private async Task<string> GenerateCodeAsync(Product product, ProductVariant? variant, ProductPackagingOption option, HashSet<string> reserved, CancellationToken cancellationToken)
    {
        var parts = new List<string> { CatalogueText.CodeFromName(product.ProductName, product.ProductCode, 12) };
        if (variant is not null)
        {
            parts.Add(variant.VariantCode.Length > 12 ? variant.VariantCode[..12].TrimEnd('-') : variant.VariantCode);
        }

        parts.Add(PackToken(option));
        var baseCode = Sanitize(string.Join('-', parts));
        var candidate = baseCode;
        for (var n = 2; reserved.Contains(candidate) || await skus.CodeExistsAsync(candidate, null, cancellationToken); n++)
        {
            candidate = $"{baseCode}-{n}";
        }

        return candidate;
    }

    private static string PackToken(ProductPackagingOption o)
    {
        if (o.IsLoose)
        {
            return $"LOOSE-{o.SellingUnit.UnitCode}";
        }

        var quantity = UnitConversionService.Format(o.PackQuantity!.Value).Replace('.', 'P');
        return o.PackUnit is { } unit ? $"{quantity}{unit.UnitCode}" : $"{o.SellingUnit.UnitCode}{quantity}";
    }

    private static string Sanitize(string value)
    {
        var code = NonCode().Replace(value.ToUpperInvariant(), "-").Trim('-');
        return code.Length > 55 ? code[..55].TrimEnd('-') : code;
    }

    private static string Label(ProductVariant? variant, ProductPackagingOption option) =>
        variant is null ? option.PackagingName : $"{variant.VariantName}, {option.PackagingName}";

    private static string? ValidateCode(string? value, string field, Dictionary<string, string[]> errors)
    {
        var code = CatalogueText.Clean(value)?.ToUpperInvariant();
        if (code is not null && !CodePattern().IsMatch(code))
        {
            Error(errors, field, "Use 1–60 letters, digits, '-', '_', '/' or '.', starting with a letter or digit.");
        }

        return code;
    }

    private static string? ValidateBarcode(string? value, string field, Dictionary<string, string[]> errors)
    {
        var barcode = CatalogueText.Clean(value);
        if (barcode is not null && !BarcodePattern().IsMatch(barcode))
        {
            Error(errors, field, "Use 4–48 letters, digits or '-' (no spaces).");
        }

        return barcode;
    }

    internal static ProductSkuResponse Map(ProductSku s)
    {
        var o = s.PackagingOption;
        var baseUnit = s.Product.BaseUnit!;
        var variant = s.Variant is null ? null : new SkuVariantSummary(s.Variant.ProductVariantId, s.Variant.VariantCode, s.Variant.VariantName, s.Variant.IsActive);
        var sellable = s.IsActive && s.Product.IsActive && (s.Variant?.IsActive ?? true) && o.IsActive;
        var displayName = string.Join(" · ", new[] { s.Product.ProductName, s.Variant?.VariantName, o.PackagingName }.OfType<string>());
        return new ProductSkuResponse(
            s.ProductSkuId,
            s.SkuCode,
            s.Barcode,
            new SkuProductSummary(s.Product.ProductId, s.Product.ProductCode, s.Product.ProductName, s.Product.IsActive),
            variant,
            o.ProductPackagingOptionId,
            o.PackagingName,
            o.PackagingType,
            ProductPackagingService.Describe(o, baseUnit),
            UnitConversionService.Summary(o.SellingUnit),
            o.PackQuantity,
            o.PackUnit is null ? null : UnitConversionService.Summary(o.PackUnit),
            o.InnerPackagingOption?.PackagingName,
            UnitConversionService.Summary(baseUnit),
            o.BaseQuantity,
            o.IsLoose,
            o.IsLoose && o.SellingUnit.AllowsDecimal,
            o.IsLoose ? o.QuantityStep ?? 1 : 1,
            s.MinOrderQuantity,
            s.MaxOrderQuantity,
            s.IsActive,
            sellable,
            displayName,
            s.CreatedAt,
            s.UpdatedAt);
    }

    [GeneratedRegex("^[A-Z0-9][A-Z0-9._/-]{0,59}$")]
    private static partial Regex CodePattern();

    [GeneratedRegex("^[0-9A-Za-z-]{4,48}$")]
    private static partial Regex BarcodePattern();

    [GeneratedRegex("[^A-Z0-9]+")]
    private static partial Regex NonCode();
}
