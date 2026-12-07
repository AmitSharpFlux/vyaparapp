using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Products;

/// <summary>
/// A variety, grade or other version of a product (e.g. Rice › Basmati). Its distinguishing values come from the
/// product's attributes that were left open for variants (Prompt 07 assignments without a product-level value).
/// </summary>
public sealed class ProductVariant : ITenantOwnedEntity
{
    public Guid ProductVariantId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ProductId { get; set; }

    /// <summary>Upper-case code, unique within the product (used in generated SKU codes).</summary>
    public required string VariantCode { get; set; }

    public required string VariantName { get; set; }
    public required string NormalizedName { get; set; }
    public string? Description { get; set; }
    public int DisplayOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<ProductVariantAttributeValue> AttributeValues { get; } = [];
}

/// <summary>A variant's value for one of its product's open attributes (a list value or text).</summary>
public sealed class ProductVariantAttributeValue : ITenantOwnedEntity
{
    public Guid ProductVariantAttributeValueId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ProductId { get; set; }
    public Guid ProductVariantId { get; set; }
    public Guid ProductAttributeId { get; set; }
    public Guid? ProductAttributeValueId { get; set; }
    public string? TextValue { get; set; }

    public ProductAttribute Attribute { get; set; } = null!;
    public ProductAttributeValue? AttributeValue { get; set; }
}
