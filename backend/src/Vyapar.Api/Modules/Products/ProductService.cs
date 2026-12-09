using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Vyapar.Api.Configuration;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Products.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Application.Common.Models;
using Vyapar.Application.Products;
using Vyapar.Application.Storage;
using Vyapar.Domain.Entities.Products;
using static Vyapar.Api.Modules.Products.ProductCategoryService;
using Vyapar.Application.Caching;

namespace Vyapar.Api.Modules.Products;

/// <summary>Products: the general identity of what the business sells. Variants, SKUs and prices come later.</summary>
public sealed partial class ProductService(
    IProductRepository products,
    IUnitRepository units,
    IProductPackagingRepository packaging,
    ProductCategoryService categories,
    ProductAttributeService attributes,
    IFileStorageService storage,
    PermissionGuard guard,
    ITenantContext tenant,
    IOptions<ProductCatalogueOptions> options,
    ITenantCache cache)
{
    private const int MaxCodeAttempts = 50;

    public async Task<PagedResult<ProductListItemResponse>> SearchAsync(ProductSearchRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ProductsView, cancellationToken);
        var index = await categories.LoadIndexAsync(cancellationToken);
        IReadOnlyCollection<Guid>? categoryIds = null;
        if (request.CategoryId is Guid categoryId)
        {
            if (index.Find(categoryId) is null)
            {
                throw new RequestValidationException(nameof(request.CategoryId), "Select a valid category.");
            }

            categoryIds = request.IncludeSubcategories ? index.SubtreeIds(categoryId) : [categoryId];
        }

        var sort = request.SortBy switch
        {
            "code" => ProductSortField.Code,
            "createdAt" => ProductSortField.CreatedAt,
            _ => ProductSortField.Name,
        };
        var criteria = new ProductSearchCriteria(CatalogueText.Clean(request.Search), categoryIds, request.IsActive, sort, request.SortDirection == "desc", request.Page, request.PageSize);
        var (items, total) = await products.SearchAsync(criteria, cancellationToken);
        return new PagedResult<ProductListItemResponse>(
            items.Select(p => new ProductListItemResponse(p.ProductId, p.ProductCode, p.ProductName, p.Brand, p.Barcode, ImageUrl(p), index.Summary(p.Category), p.IsActive, p.CreatedAt, p.UpdatedAt)).ToList(),
            request.Page,
            request.PageSize,
            total);
    }

    public async Task<ProductResponse> GetAsync(Guid productId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductsView, cancellationToken);
        return await cache.GetOrCreateAsync($"product:{productId:N}", [CacheRegion.Catalogue], perShop: false,
            async ct => await ResponseAsync(await FindAsync(productId, ct), ct), cancellationToken);
    }

    public async Task<ProductResponse> CreateAsync(CreateProductRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ProductsCreate, cancellationToken);
        var values = await ValidateAsync(request, existing: null, cancellationToken);
        var product = new Product
        {
            TenantId = tenant.CurrentTenantId ?? throw new InvalidOperationException("Tenant context required."),
            ProductCode = values.Code ?? await GenerateCodeAsync(cancellationToken),
            ProductName = values.Name,
            NormalizedName = CatalogueText.NormalizeName(values.Name),
            ProductCategoryId = request.ProductCategoryId,
            BaseUnitId = values.BaseUnitId,
            Brand = values.Brand,
            Description = values.Description,
            Barcode = values.Barcode,
            CreatedByUserId = tenant.CurrentUserId,
        };
        products.Add(product);
        if (request.Attributes is { Count: > 0 })
        {
            await attributes.ApplyAssignmentsAsync(product, request.Attributes, nameof(request.Attributes), cancellationToken);
        }

        await products.SaveChangesAsync(cancellationToken);
        return await ResponseAsync(await FindAsync(product.ProductId, cancellationToken), cancellationToken);
    }

    public async Task<ProductResponse> UpdateAsync(Guid productId, UpdateProductRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ProductsUpdate, cancellationToken);
        var product = await FindAsync(productId, cancellationToken);
        var values = await ValidateAsync(request, product, cancellationToken);
        var categoryChanged = product.ProductCategoryId != request.ProductCategoryId || product.BaseUnitId != values.BaseUnitId;
        if (product.BaseUnitId != values.BaseUnitId && product.BaseUnitId is not null && await packaging.AnyForProductAsync(productId, cancellationToken))
        {
            throw new BusinessRuleViolationException("The base unit cannot change while packaging options exist; their contents are measured in it.", "base_unit_in_use");
        }

        product.ProductCode = values.Code!;
        product.ProductName = values.Name;
        product.NormalizedName = CatalogueText.NormalizeName(values.Name);
        product.ProductCategoryId = request.ProductCategoryId;
        product.BaseUnitId = values.BaseUnitId;
        product.Brand = values.Brand;
        product.Description = values.Description;
        product.Barcode = values.Barcode;
        product.UpdatedAt = DateTimeOffset.UtcNow;
        await products.SaveChangesAsync(cancellationToken);
        if (categoryChanged)
        {
            // Categories and units are read untracked, so navigations are cleared when FKs change; reload them.
            product = await FindAsync(productId, cancellationToken);
        }

        return await ResponseAsync(product, cancellationToken);
    }

    /// <summary>Products are never hard-deleted (future orders and invoices refer to them); they are deactivated.</summary>
    public async Task<ProductResponse> SetActivationAsync(Guid productId, bool isActive, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductsDelete, cancellationToken);
        var product = await FindAsync(productId, cancellationToken);
        if (isActive && !product.IsActive && !product.Category.IsActive)
        {
            throw new BusinessRuleViolationException("The product's category is inactive. Activate the category or move the product first.", "category_inactive");
        }

        if (product.IsActive != isActive)
        {
            product.IsActive = isActive;
            product.UpdatedAt = DateTimeOffset.UtcNow;
            await products.SaveChangesAsync(cancellationToken);
        }

        return await ResponseAsync(product, cancellationToken);
    }

    public async Task<IReadOnlyList<ProductAttributeAssignmentResponse>> GetAttributesAsync(Guid productId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductsView, cancellationToken);
        return MapAssignments(await FindAsync(productId, cancellationToken));
    }

    /// <summary>Replaces the product's attribute assignments with the given set.</summary>
    public async Task<IReadOnlyList<ProductAttributeAssignmentResponse>> SetAttributesAsync(Guid productId, SetProductAttributesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ProductsUpdate, cancellationToken);
        var product = await FindAsync(productId, cancellationToken);
        await attributes.ApplyAssignmentsAsync(product, request.Attributes ?? [], nameof(request.Attributes), cancellationToken);
        product.UpdatedAt = DateTimeOffset.UtcNow;
        await products.SaveChangesAsync(cancellationToken);
        return MapAssignments(await FindAsync(productId, cancellationToken));
    }

    internal async Task<Product> FindAsync(Guid productId, CancellationToken cancellationToken) =>
        await products.GetAsync(productId, includeDetails: true, cancellationToken) ?? throw new ResourceNotFoundException("Product not found.");

    internal Task SaveAsync(CancellationToken cancellationToken) => products.SaveChangesAsync(cancellationToken);

    internal async Task<ProductResponse> ResponseAsync(Product p, CancellationToken cancellationToken)
    {
        var index = await categories.LoadIndexAsync(cancellationToken);
        var category = index.Find(p.ProductCategoryId) ?? p.Category;
        var baseUnit = p.BaseUnit is null ? null : UnitConversionService.Summary(p.BaseUnit);
        return new ProductResponse(p.ProductId, p.ProductCode, p.ProductName, p.Brand, p.Description, p.Barcode, ImageUrl(p), index.Summary(category), baseUnit, p.IsActive, MapAssignments(p), p.CreatedAt, p.UpdatedAt);
    }

    private static List<ProductAttributeAssignmentResponse> MapAssignments(Product p) =>
        p.AttributeAssignments
            .OrderBy(a => a.Attribute.DisplayOrder).ThenBy(a => a.Attribute.AttributeName, StringComparer.OrdinalIgnoreCase)
            .Select(a => new ProductAttributeAssignmentResponse(
                a.ProductAttributeId,
                a.Attribute.AttributeCode,
                a.Attribute.AttributeName,
                a.Attribute.DataType,
                a.Attribute.IsVariantDimension,
                a.Attribute.IsActive,
                a.ProductAttributeValueId,
                a.AttributeValue?.Value ?? a.TextValue))
            .ToList();

    private string? ImageUrl(Product p) => p.ImageStorageKey is null ? null : storage.GetPublicUrl(p.ImageStorageKey);

    private sealed record ProductValues(string Name, string? Code, Guid? BaseUnitId, string? Brand, string? Description, string? Barcode);

    private async Task<ProductValues> ValidateAsync(IProductFields request, Product? existing, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        var name = CatalogueText.Clean(request.ProductName);
        if (name is null || name.Length > 200)
        {
            Error(errors, nameof(request.ProductName), "Enter a product name of at most 200 characters.");
        }

        var code = CatalogueText.Clean(request.ProductCode)?.ToUpperInvariant();
        if (code is null && existing is not null)
        {
            Error(errors, nameof(request.ProductCode), "Product code is required.");
        }
        else if (code is not null && !CodePattern().IsMatch(code))
        {
            Error(errors, nameof(request.ProductCode), "Use 1–40 letters, digits, '-', '_', '/' or '.', starting with a letter or digit.");
        }

        var index = await categories.LoadIndexAsync(cancellationToken);
        var category = index.Find(request.ProductCategoryId);
        if (category is null)
        {
            Error(errors, nameof(request.ProductCategoryId), "Select a valid category.");
        }
        else if (!category.IsActive && existing?.ProductCategoryId != request.ProductCategoryId)
        {
            Error(errors, nameof(request.ProductCategoryId), "The category is inactive.");
        }

        if (request.BaseUnitId is Guid unitId)
        {
            var unit = await units.GetUnitAsync(unitId, cancellationToken);
            if (unit is null)
            {
                Error(errors, nameof(request.BaseUnitId), "Select a valid unit.");
            }
            else if (!unit.IsActive && existing?.BaseUnitId != unitId)
            {
                Error(errors, nameof(request.BaseUnitId), $"The unit {unit.UnitName} is inactive.");
            }
        }

        var brand = CatalogueText.Clean(request.Brand);
        if (brand is { Length: > 100 })
        {
            Error(errors, nameof(request.Brand), "Brand must be at most 100 characters.");
        }

        var description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        if (description is { Length: > 2000 })
        {
            Error(errors, nameof(request.Description), "Description must be at most 2000 characters.");
        }

        var barcode = CatalogueText.Clean(request.Barcode);
        if (barcode is not null && !BarcodePattern().IsMatch(barcode))
        {
            Error(errors, nameof(request.Barcode), "Use 4–48 letters, digits or '-' (no spaces).");
        }

        ThrowIfAny(errors);
        if (code is not null && await products.CodeExistsAsync(code, existing?.ProductId, cancellationToken))
        {
            Error(errors, nameof(request.ProductCode), "This product code is already used.");
        }

        if (barcode is not null && await products.BarcodeExistsAsync(barcode, existing?.ProductId, cancellationToken))
        {
            Error(errors, nameof(request.Barcode), "Another product already uses this barcode.");
        }

        ThrowIfAny(errors);
        return new ProductValues(name!, code, request.BaseUnitId, brand, description, barcode);
    }

    /// <summary>Next free generated code; skips numbers already taken by manually entered codes.</summary>
    private async Task<string> GenerateCodeAsync(CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < MaxCodeAttempts; attempt++)
        {
            var number = await products.ReserveProductNumberAsync(cancellationToken);
            var code = options.Value.ProductCodePrefix + number.ToString(new string('0', options.Value.ProductCodeDigits), CultureInfo.InvariantCulture);
            if (!await products.CodeExistsAsync(code, null, cancellationToken))
            {
                return code;
            }
        }

        throw new BusinessRuleViolationException("A product code could not be generated. Enter a code manually.", "code_generation_failed");
    }

    [GeneratedRegex("^[A-Z0-9][A-Z0-9._/-]{0,39}$")]
    private static partial Regex CodePattern();

    [GeneratedRegex("^[0-9A-Za-z-]{4,48}$")]
    private static partial Regex BarcodePattern();
}
