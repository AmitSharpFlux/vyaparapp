namespace Vyapar.Api.Modules.Products.DTOs;

/// <param name="Level">1 for top-level categories.</param>
/// <param name="Path">Names from the top level down to this category, e.g. ["Rice", "Basmati Rice"].</param>
/// <param name="ProductCount">Products directly in this category (not in subcategories).</param>
public sealed record ProductCategoryResponse(
    Guid ProductCategoryId,
    Guid? ParentCategoryId,
    string CategoryCode,
    string CategoryName,
    string? Description,
    string? ImageUrl,
    int DisplayOrder,
    bool IsActive,
    int Level,
    IReadOnlyList<string> Path,
    int SubcategoryCount,
    int ProductCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <param name="TotalProductCount">Products in this category and all its subcategories.</param>
public sealed record ProductCategoryTreeNode(
    Guid ProductCategoryId,
    string CategoryCode,
    string CategoryName,
    string? ImageUrl,
    int DisplayOrder,
    bool IsActive,
    int Level,
    int ProductCount,
    int TotalProductCount,
    IReadOnlyList<ProductCategoryTreeNode> Children);

/// <summary>A short reference to a category, with its path for display.</summary>
public sealed record ProductCategorySummary(Guid ProductCategoryId, string CategoryCode, string CategoryName, IReadOnlyList<string> Path, bool IsActive);

public sealed record ProductCategorySearchRequest
{
    /// <summary>Matches category name or code (contains).</summary>
    [System.ComponentModel.DataAnnotations.MaxLength(100)] public string? Search { get; init; }
    public bool? IsActive { get; init; }

    /// <summary>Only direct children of this category.</summary>
    public Guid? ParentCategoryId { get; init; }

    /// <summary>With <see cref="ParentCategoryId"/> null: true lists only top-level categories.</summary>
    public bool TopLevelOnly { get; init; }
}

/// <param name="DeactivatedCount">Categories deactivated, including subcategories.</param>
public sealed record CategoryActivationResponse(ProductCategoryResponse Category, int DeactivatedCount);
