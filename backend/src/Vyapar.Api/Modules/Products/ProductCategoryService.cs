using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Vyapar.Api.Configuration;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Products.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Products;
using Vyapar.Application.Storage;
using Vyapar.Domain.Entities.Products;
using Vyapar.Application.Caching;

namespace Vyapar.Api.Modules.Products;

/// <summary>
/// Category hierarchy of the business: any number of levels (bounded by configuration), no cycles, sibling names
/// unique, and no deletion while products or subcategories depend on a category.
/// </summary>
public sealed partial class ProductCategoryService(
    IProductCategoryRepository categories,
    IFileStorageService storage,
    PermissionGuard guard,
    IOptions<ProductCatalogueOptions> options,
    ITenantCache cache)
{
    private int MaxDepth => options.Value.MaxCategoryDepth;

    public async Task<IReadOnlyList<ProductCategoryResponse>> SearchAsync(ProductCategorySearchRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ProductsView, cancellationToken);
        var (index, counts) = await LoadAsync(cancellationToken);
        IEnumerable<ProductCategory> query = index.All;
        if (request.ParentCategoryId is Guid parentId)
        {
            query = query.Where(x => x.ParentCategoryId == parentId);
        }
        else if (request.TopLevelOnly)
        {
            query = query.Where(x => x.ParentCategoryId is null);
        }

        if (request.IsActive is bool active)
        {
            query = query.Where(x => x.IsActive == active);
        }

        if (CatalogueText.Clean(request.Search) is { } term)
        {
            var normalized = CatalogueText.NormalizeName(term);
            query = query.Where(x => x.NormalizedName.Contains(normalized, StringComparison.Ordinal)
                || x.CategoryCode.Contains(term.ToUpperInvariant(), StringComparison.Ordinal));
        }

        // Tree order: each category directly after its parent, siblings by display order then name.
        return query
            .Select(x => (Category: x, SortKey: string.Join(" / ", index.Lineage(x.ProductCategoryId).Select(l => $"{l.DisplayOrder:0000}{l.NormalizedName}"))))
            .OrderBy(x => x.SortKey, StringComparer.Ordinal)
            .Select(x => Map(x.Category, index, counts))
            .ToList();
    }

    public async Task<IReadOnlyList<ProductCategoryTreeNode>> GetTreeAsync(bool includeInactive, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductsView, cancellationToken);
        return await cache.GetOrCreateAsync($"categories:tree:{includeInactive}", [CacheRegion.Catalogue], perShop: false,
            ct => BuildTreeAsync(includeInactive, ct), cancellationToken);
    }

    private async Task<IReadOnlyList<ProductCategoryTreeNode>> BuildTreeAsync(bool includeInactive, CancellationToken cancellationToken)
    {
        var (index, counts) = await LoadAsync(cancellationToken);

        ProductCategoryTreeNode Node(ProductCategory c, int level)
        {
            var children = index.Children(c.ProductCategoryId).Where(x => includeInactive || x.IsActive).Select(x => Node(x, level + 1)).ToList();
            var own = counts.GetValueOrDefault(c.ProductCategoryId);
            return new ProductCategoryTreeNode(c.ProductCategoryId, c.CategoryCode, c.CategoryName, ImageUrl(c), c.DisplayOrder, c.IsActive, level, own, own + children.Sum(x => x.TotalProductCount), children);
        }

        return index.Children(null).Where(x => includeInactive || x.IsActive).Select(x => Node(x, 1)).ToList();
    }

    public async Task<ProductCategoryResponse> GetAsync(Guid categoryId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductsView, cancellationToken);
        return await ResponseAsync(categoryId, cancellationToken);
    }

    public async Task<ProductCategoryResponse> CreateAsync(CreateProductCategoryRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ProductCategoriesManage, cancellationToken);
        var (index, _) = await LoadAsync(cancellationToken);
        var errors = new Dictionary<string, string[]>();
        var name = ValidateName(request.CategoryName, errors);
        var code = ValidateCode(request.CategoryCode, errors, required: false);
        if (request.ParentCategoryId is Guid parentId)
        {
            ValidateParent(index, parentId, movingCategoryId: null, errors);
        }

        ValidateDescription(request.Description, errors);
        ThrowIfAny(errors);
        var normalized = CatalogueText.NormalizeName(name!);
        RequireUnique(index, request.ParentCategoryId, normalized, code, excludeId: null);

        var category = new ProductCategory
        {
            ParentCategoryId = request.ParentCategoryId,
            CategoryName = name!,
            NormalizedName = normalized,
            CategoryCode = code ?? CatalogueText.Unique(CatalogueText.CodeFromName(name!, "CAT"), c => index.All.Any(x => x.CategoryCode == c)),
            Description = CatalogueText.Clean(request.Description),
            DisplayOrder = request.DisplayOrder,
        };
        categories.Add(category);
        await categories.SaveChangesAsync(cancellationToken);
        return await ResponseAsync(category.ProductCategoryId, cancellationToken);
    }

    public async Task<ProductCategoryResponse> UpdateAsync(Guid categoryId, UpdateProductCategoryRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ProductCategoriesManage, cancellationToken);
        var category = await FindAsync(categoryId, cancellationToken);
        var (index, _) = await LoadAsync(cancellationToken);
        var errors = new Dictionary<string, string[]>();
        var name = ValidateName(request.CategoryName, errors);
        var code = ValidateCode(request.CategoryCode, errors, required: true);
        if (request.ParentCategoryId is Guid parentId && parentId != category.ParentCategoryId)
        {
            ValidateParent(index, parentId, categoryId, errors);
            if (category.IsActive && index.Find(parentId) is { IsActive: false })
            {
                Error(errors, nameof(request.ParentCategoryId), "An active category cannot be moved under an inactive one.");
            }
        }

        ValidateDescription(request.Description, errors);
        ThrowIfAny(errors);
        var normalized = CatalogueText.NormalizeName(name!);
        RequireUnique(index, request.ParentCategoryId, normalized, code, excludeId: categoryId);

        category.ParentCategoryId = request.ParentCategoryId;
        category.CategoryName = name!;
        category.NormalizedName = normalized;
        category.CategoryCode = code!;
        category.Description = CatalogueText.Clean(request.Description);
        category.DisplayOrder = request.DisplayOrder;
        category.UpdatedAt = DateTimeOffset.UtcNow;
        await categories.SaveChangesAsync(cancellationToken);
        return await ResponseAsync(categoryId, cancellationToken);
    }

    /// <summary>
    /// Deactivating hides the category and all its subcategories from pickers (products keep their category).
    /// Reactivating applies to the category only, and needs an active parent.
    /// </summary>
    public async Task<CategoryActivationResponse> SetActivationAsync(Guid categoryId, bool isActive, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductCategoriesManage, cancellationToken);
        var category = await FindAsync(categoryId, cancellationToken);
        var (index, _) = await LoadAsync(cancellationToken);
        var changed = 0;
        var now = DateTimeOffset.UtcNow;
        if (isActive && !category.IsActive)
        {
            if (category.ParentCategoryId is Guid parentId && index.Find(parentId) is { IsActive: false })
            {
                throw new BusinessRuleViolationException("Activate the parent category first.", "parent_inactive");
            }

            category.IsActive = true;
            category.UpdatedAt = now;
        }
        else if (!isActive)
        {
            var subtree = await categories.GetManyAsync(index.SubtreeIds(categoryId), cancellationToken);
            foreach (var item in subtree.Where(x => x.IsActive))
            {
                item.IsActive = false;
                item.UpdatedAt = now;
                changed++;
            }
        }

        await categories.SaveChangesAsync(cancellationToken);
        return new CategoryActivationResponse(await ResponseAsync(categoryId, cancellationToken), changed);
    }

    /// <summary>Deletes an unused category. Categories with subcategories or products return 409 <c>category_in_use</c>.</summary>
    public async Task DeleteAsync(Guid categoryId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductCategoriesManage, cancellationToken);
        var category = await FindAsync(categoryId, cancellationToken);
        var subcategories = await categories.CountChildrenAsync(categoryId, cancellationToken);
        var products = await categories.CountProductsAsync(categoryId, cancellationToken);
        if (subcategories > 0 || products > 0)
        {
            throw new BusinessRuleViolationException(
                $"This category has {subcategories} subcategories and {products} products. Move or remove them first, or deactivate the category instead.",
                "category_in_use",
                new { subcategoryCount = subcategories, productCount = products });
        }

        var imageKey = category.ImageStorageKey;
        categories.Remove(category);
        await categories.SaveChangesAsync(cancellationToken);
        if (imageKey is not null)
        {
            await storage.DeleteAsync(imageKey, cancellationToken);
        }
    }

    internal async Task<ProductCategoryIndex> LoadIndexAsync(CancellationToken cancellationToken) =>
        new(await categories.ListAllAsync(cancellationToken));

    internal async Task<ProductCategory> FindAsync(Guid categoryId, CancellationToken cancellationToken) =>
        await categories.GetAsync(categoryId, cancellationToken) ?? throw new ResourceNotFoundException("Category not found.");

    internal Task SaveAsync(CancellationToken cancellationToken) => categories.SaveChangesAsync(cancellationToken);

    internal async Task<ProductCategoryResponse> ResponseAsync(Guid categoryId, CancellationToken cancellationToken)
    {
        var (index, counts) = await LoadAsync(cancellationToken);
        var category = index.Find(categoryId) ?? throw new ResourceNotFoundException("Category not found.");
        return Map(category, index, counts);
    }

    private async Task<(ProductCategoryIndex Index, Dictionary<Guid, int> Counts)> LoadAsync(CancellationToken cancellationToken) =>
        (await LoadIndexAsync(cancellationToken), await categories.CountProductsByCategoryAsync(cancellationToken));

    private ProductCategoryResponse Map(ProductCategory c, ProductCategoryIndex index, Dictionary<Guid, int> counts) => new(
        c.ProductCategoryId,
        c.ParentCategoryId,
        c.CategoryCode,
        c.CategoryName,
        c.Description,
        ImageUrl(c),
        c.DisplayOrder,
        c.IsActive,
        index.Level(c.ProductCategoryId),
        index.Path(c.ProductCategoryId),
        index.Children(c.ProductCategoryId).Count(),
        counts.GetValueOrDefault(c.ProductCategoryId),
        c.CreatedAt,
        c.UpdatedAt);

    private string? ImageUrl(ProductCategory c) => c.ImageStorageKey is null ? null : storage.GetPublicUrl(c.ImageStorageKey);

    private void ValidateParent(ProductCategoryIndex index, Guid parentId, Guid? movingCategoryId, Dictionary<string, string[]> errors)
    {
        const string field = nameof(CreateProductCategoryRequest.ParentCategoryId);
        var parent = index.Find(parentId);
        if (parent is null)
        {
            Error(errors, field, "Select a valid parent category.");
            return;
        }

        if (movingCategoryId is Guid moving)
        {
            if (index.SubtreeIds(moving).Contains(parentId))
            {
                Error(errors, field, "A category cannot be moved under itself or one of its subcategories.");
                return;
            }

            if (index.Level(parentId) + index.Height(moving) > MaxDepth)
            {
                Error(errors, field, $"Categories can be at most {MaxDepth} levels deep.");
            }

            return;
        }

        if (!parent.IsActive)
        {
            Error(errors, field, "The parent category is inactive.");
        }

        if (index.Level(parentId) + 1 > MaxDepth)
        {
            Error(errors, field, $"Categories can be at most {MaxDepth} levels deep.");
        }
    }

    private static void RequireUnique(ProductCategoryIndex index, Guid? parentId, string normalizedName, string? code, Guid? excludeId)
    {
        var errors = new Dictionary<string, string[]>();
        if (index.All.Any(x => x.ParentCategoryId == parentId && x.NormalizedName == normalizedName && x.ProductCategoryId != excludeId))
        {
            Error(errors, nameof(CreateProductCategoryRequest.CategoryName), "A category with this name already exists at this level.");
        }

        if (code is not null && index.All.Any(x => x.CategoryCode == code && x.ProductCategoryId != excludeId))
        {
            Error(errors, nameof(CreateProductCategoryRequest.CategoryCode), "This category code is already used.");
        }

        ThrowIfAny(errors);
    }

    private static string? ValidateName(string? value, Dictionary<string, string[]> errors)
    {
        var name = CatalogueText.Clean(value);
        if (name is null)
        {
            Error(errors, nameof(CreateProductCategoryRequest.CategoryName), "Category name is required.");
        }
        else if (name.Length > 150)
        {
            Error(errors, nameof(CreateProductCategoryRequest.CategoryName), "Category name must be at most 150 characters.");
        }

        return name;
    }

    private static string? ValidateCode(string? value, Dictionary<string, string[]> errors, bool required)
    {
        var code = CatalogueText.Clean(value)?.ToUpperInvariant();
        if (code is null)
        {
            if (required)
            {
                Error(errors, nameof(CreateProductCategoryRequest.CategoryCode), "Category code is required.");
            }

            return null;
        }

        if (!CodePattern().IsMatch(code))
        {
            Error(errors, nameof(CreateProductCategoryRequest.CategoryCode), "Use 1–40 letters, digits, '-' or '_', starting with a letter or digit.");
        }

        return code;
    }

    private static void ValidateDescription(string? value, Dictionary<string, string[]> errors)
    {
        if (value is { Length: > 1000 })
        {
            Error(errors, nameof(CreateProductCategoryRequest.Description), "Description must be at most 1000 characters.");
        }
    }

    internal static void Error(Dictionary<string, string[]> errors, string field, string message) =>
        errors[field] = errors.TryGetValue(field, out var existing) ? [.. existing, message] : [message];

    internal static void ThrowIfAny(Dictionary<string, string[]> errors)
    {
        if (errors.Count > 0)
        {
            throw new RequestValidationException(errors);
        }
    }

    [GeneratedRegex("^[A-Z0-9][A-Z0-9_-]{0,39}$")]
    private static partial Regex CodePattern();
}
