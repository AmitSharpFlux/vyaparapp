namespace Vyapar.Api.Modules.Products.DTOs;

public sealed record SkuProductSummary(Guid ProductId, string ProductCode, string ProductName, bool IsActive);

public sealed record SkuVariantSummary(Guid ProductVariantId, string VariantCode, string VariantName, bool IsActive);

/// <summary>
/// A sellable item with its packaging and unit rules. <see cref="ConversionFactorToBase"/> is the content of one
/// selling unit in the product's base unit (a 500 g packet of a kg-based product: 0.5).
/// </summary>
public sealed record ProductSkuResponse(
    Guid ProductSkuId,
    string SkuCode,
    string? Barcode,
    SkuProductSummary Product,
    SkuVariantSummary? Variant,
    Guid ProductPackagingOptionId,
    string PackagingName,
    string PackagingType,
    string PackagingDescription,
    UnitSummary SellingUnit,
    decimal? PackQuantity,
    UnitSummary? PackUnit,
    string? InnerPackagingName,
    UnitSummary BaseUnit,
    decimal ConversionFactorToBase,
    bool IsLoose,
    bool AllowsDecimalQuantity,
    decimal QuantityStep,
    decimal MinOrderQuantity,
    decimal? MaxOrderQuantity,
    bool IsActive,
    bool IsSellable,
    string DisplayName,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <param name="BaseQuantity">The quantity expressed in the product's base unit.</param>
public sealed record QuantityCheckResponse(bool IsValid, decimal Quantity, decimal BaseQuantity, UnitSummary BaseUnit, IReadOnlyList<string> Errors);

public static class SkuMatchStatuses
{
    /// <summary>The query is exactly one SKU's code or barcode; safe to select without asking.</summary>
    public const string Exact = "exact";

    /// <summary>One SKU matched by name; the user must still confirm it.</summary>
    public const string SingleMatch = "single";

    /// <summary>Several SKUs matched; the user must choose. Never auto-selected.</summary>
    public const string Ambiguous = "ambiguous";

    public const string None = "none";
}

public sealed record SkuMatchVariantGroup(SkuVariantSummary? Variant, IReadOnlyList<ProductSkuResponse> Skus);

public sealed record SkuMatchProductGroup(SkuProductSummary Product, IReadOnlyList<SkuMatchVariantGroup> Variants);

/// <param name="SelectedSkuId">Set only for <see cref="SkuMatchStatuses.Exact"/>; otherwise the caller must pick.</param>
/// <param name="Truncated">More SKUs matched than were returned; the query should be narrowed.</param>
public sealed record SkuMatchResponse(
    string Query,
    string Status,
    bool RequiresConfirmation,
    Guid? SelectedSkuId,
    int MatchCount,
    bool Truncated,
    string Message,
    IReadOnlyList<SkuMatchProductGroup> Products);
