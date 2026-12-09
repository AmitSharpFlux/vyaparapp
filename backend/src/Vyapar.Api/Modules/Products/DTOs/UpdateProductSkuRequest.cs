using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Products.DTOs;

/// <summary>Product, variant and packaging are fixed; a different combination is a different SKU.</summary>
public sealed class UpdateProductSkuRequest
{
    [Required, MaxLength(60)] public string SkuCode { get; init; } = string.Empty;
    [MaxLength(48)] public string? Barcode { get; init; }
    public decimal MinOrderQuantity { get; init; }
    public decimal? MaxOrderQuantity { get; init; }
}

public sealed class ProductSkuSearchRequest
{
    /// <summary>Words, each matched (contains) against SKU code, product name, brand, variant or packaging name; or an exact barcode.</summary>
    [MaxLength(60)] public string? Search { get; init; }

    public Guid? ProductId { get; init; }
    public Guid? ProductVariantId { get; init; }
    public bool? IsActive { get; init; }
    [Range(1, int.MaxValue)] public int Page { get; init; } = 1;
    [Range(1, 100)] public int PageSize { get; init; } = 20;
}
