using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Products.DTOs;

public sealed class CreateProductSkuRequest
{
    /// <summary>Required when the product has active variants; must be empty when it has none.</summary>
    public Guid? ProductVariantId { get; init; }

    public Guid ProductPackagingOptionId { get; init; }

    /// <summary>Optional; generated when empty (e.g. RICE-BASMATI-5KG). An existing code is never overwritten.</summary>
    [MaxLength(60)] public string? SkuCode { get; init; }

    [MaxLength(48)] public string? Barcode { get; init; }

    /// <summary>In selling units; defaults to 1 pack, or one quantity step for loose sales.</summary>
    public decimal? MinOrderQuantity { get; init; }

    public decimal? MaxOrderQuantity { get; init; }
}

/// <summary>Creates several SKUs at once; nothing is saved unless every item is valid.</summary>
public sealed class BulkCreateProductSkusRequest
{
    public IReadOnlyList<CreateProductSkuRequest> Items { get; init; } = [];
}

public sealed class GenerateSkuCodeRequest
{
    public Guid? ProductVariantId { get; init; }
    public Guid ProductPackagingOptionId { get; init; }
}

public sealed record GeneratedSkuCodeResponse(string SkuCode);

public sealed class QuantityCheckRequest
{
    public decimal Quantity { get; init; }
}
