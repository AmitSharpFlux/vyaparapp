using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Products;

/// <summary>
/// A node in the business's category tree (adjacency list: any depth, bounded by configuration).
/// Categories are business data: nothing is seeded or required.
/// </summary>
public sealed class ProductCategory : ITenantOwnedEntity
{
    public Guid ProductCategoryId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }

    /// <summary>Null for a top-level category.</summary>
    public Guid? ParentCategoryId { get; set; }

    /// <summary>Upper-case code, unique within the business.</summary>
    public required string CategoryCode { get; set; }

    public required string CategoryName { get; set; }

    /// <summary>Lower-case, whitespace-collapsed name for case-insensitive search and sibling uniqueness.</summary>
    public required string NormalizedName { get; set; }

    public string? Description { get; set; }

    /// <summary>File storage key; never a file's bytes.</summary>
    public string? ImageStorageKey { get; set; }

    public int DisplayOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
