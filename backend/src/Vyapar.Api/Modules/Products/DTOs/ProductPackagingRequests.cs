using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Products.DTOs;

/// <summary>
/// Loose: <see cref="SellingUnitId"/> is a measurable unit (kg) and <see cref="QuantityStep"/> the smallest
/// increment. Fixed: either <see cref="PackQuantity"/> of <see cref="PackUnitId"/> (1 bag = 25 kg) or
/// <see cref="PackQuantity"/> inner packs (1 box = 12 × <see cref="InnerPackagingOptionId"/>).
/// </summary>
public sealed class ProductPackagingRequest
{
    /// <summary><c>loose</c> or <c>fixed</c>.</summary>
    [Required] public string PackagingType { get; init; } = string.Empty;

    /// <summary>Optional; generated when empty (e.g. "25 kg bag", "Loose (kg)").</summary>
    [MaxLength(100)] public string? PackagingName { get; init; }

    /// <summary>Restricts the option to one variant; null makes it available to all variants.</summary>
    public Guid? ProductVariantId { get; init; }

    public Guid SellingUnitId { get; init; }
    public decimal? PackQuantity { get; init; }
    public Guid? PackUnitId { get; init; }
    public Guid? InnerPackagingOptionId { get; init; }
    public decimal? QuantityStep { get; init; }
    [Range(0, 9999)] public int DisplayOrder { get; init; }
}

public sealed record ProductPackagingResponse(
    Guid ProductPackagingOptionId,
    Guid ProductId,
    Guid? ProductVariantId,
    string PackagingType,
    string PackagingName,
    UnitSummary SellingUnit,
    decimal? PackQuantity,
    UnitSummary? PackUnit,
    Guid? InnerPackagingOptionId,
    string? InnerPackagingName,
    decimal? QuantityStep,
    decimal BaseQuantity,
    UnitSummary BaseUnit,
    bool AllowsDecimalQuantity,
    string Description,
    int DisplayOrder,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);
