using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Products;

/// <summary>
/// A sellable item: one product, optionally one variant, and one packaging option. Codes and barcodes are unique
/// within the business; each product/variant/packaging combination has at most one SKU.
/// </summary>
public sealed class ProductSku : ITenantOwnedEntity
{
    public Guid ProductSkuId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ProductId { get; set; }
    public Guid? ProductVariantId { get; set; }
    public Guid ProductPackagingOptionId { get; set; }
    public required string SkuCode { get; set; }
    public string? Barcode { get; set; }

    /// <summary>In selling units (packs for fixed packaging, measured quantity for loose).</summary>
    public decimal MinOrderQuantity { get; set; } = 1;

    public decimal? MaxOrderQuantity { get; set; }
    public bool IsActive { get; set; } = true;
    public Guid? CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Product Product { get; set; } = null!;
    public ProductVariant? Variant { get; set; }
    public ProductPackagingOption PackagingOption { get; set; } = null!;
}
