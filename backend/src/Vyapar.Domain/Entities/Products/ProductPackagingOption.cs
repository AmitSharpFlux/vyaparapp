using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Products;

public static class PackagingTypes
{
    /// <summary>Sold by measured quantity in the selling unit (e.g. 2.5 kg of loose rice).</summary>
    public const string Loose = "loose";

    /// <summary>Sold in whole packs of a set content (e.g. a 25 kg bag, a box of 12 bottles).</summary>
    public const string Fixed = "fixed";

    public static readonly IReadOnlyList<string> All = [Loose, Fixed];
}

/// <summary>
/// How a product (or one of its variants) is sold. Fixed packs hold <see cref="PackQuantity"/> of
/// <see cref="PackUnitId"/> (1 bag = 25 kg) or of an inner pack (1 box = 12 × 1 L bottle). Loose options sell by
/// the selling unit itself. <see cref="BaseQuantity"/> is the content of one selling unit in the product's base
/// unit, derived from the stored unit conversions when the option is saved. Prices are not part of packaging.
/// </summary>
public sealed class ProductPackagingOption : ITenantOwnedEntity
{
    public Guid ProductPackagingOptionId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ProductId { get; set; }

    /// <summary>Null: available to every variant of the product.</summary>
    public Guid? ProductVariantId { get; set; }

    /// <summary><see cref="PackagingTypes"/>.</summary>
    public required string PackagingType { get; set; }

    public required string PackagingName { get; set; }
    public Guid SellingUnitId { get; set; }

    /// <summary>Fixed packs: content per selling unit. Null for loose options.</summary>
    public decimal? PackQuantity { get; set; }

    /// <summary>Fixed packs: unit of the content (kg, L, piece). Null when the content is an inner pack.</summary>
    public Guid? PackUnitId { get; set; }

    /// <summary>Fixed packs of packs: the inner packaging option (same product).</summary>
    public Guid? InnerPackagingOptionId { get; set; }

    /// <summary>Loose options: the smallest increment that can be sold (e.g. 0.25 kg).</summary>
    public decimal? QuantityStep { get; set; }

    /// <summary>Content of one selling unit in the product's base unit.</summary>
    public decimal BaseQuantity { get; set; }

    public int DisplayOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Product Product { get; set; } = null!;
    public MeasurementUnit SellingUnit { get; set; } = null!;
    public MeasurementUnit? PackUnit { get; set; }
    public ProductPackagingOption? InnerPackagingOption { get; set; }

    public bool IsLoose => PackagingType == PackagingTypes.Loose;
}
