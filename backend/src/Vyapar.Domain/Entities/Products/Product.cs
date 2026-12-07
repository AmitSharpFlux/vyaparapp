using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Products;

/// <summary>
/// The general identity of a product (e.g. "Basmati Rice"). Varieties, grades, pack sizes and selling units
/// belong to variants/SKUs, not to separate products. Products are business-wide; per-shop availability can be
/// added later as a (tenant_id, product_id, shop_id) table without duplicating products.
/// </summary>
public sealed class Product : ITenantOwnedEntity
{
    public Guid ProductId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }

    /// <summary>Upper-case code, generated (PRD-000001) or entered; unique within the business.</summary>
    public required string ProductCode { get; set; }

    public required string ProductName { get; set; }
    public required string NormalizedName { get; set; }
    public Guid ProductCategoryId { get; set; }

    /// <summary>
    /// Unit in which the product's stock and pack contents are expressed (kg for rice, L for oil, piece for soap).
    /// Required before packaging can be configured.
    /// </summary>
    public Guid? BaseUnitId { get; set; }

    public string? Brand { get; set; }
    public string? Description { get; set; }
    public string? ImageStorageKey { get; set; }

    /// <summary>Optional product-level barcode, unique within the business. SKU barcodes come with variants.</summary>
    public string? Barcode { get; set; }

    public bool IsActive { get; set; } = true;
    public Guid? CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ProductCategory Category { get; set; } = null!;
    public MeasurementUnit? BaseUnit { get; set; }
    public ICollection<ProductAttributeAssignment> AttributeAssignments { get; } = [];
}

/// <summary>Last generated product number per business, for atomic code generation.</summary>
public sealed class ProductCodeSequence : ITenantOwnedEntity
{
    public Guid TenantId { get; set; }
    public long LastValue { get; set; }
}
