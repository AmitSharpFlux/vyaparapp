using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Products.DTOs;

/// <summary>A variant's value for one of its product's open attributes (assigned without a product-level value).</summary>
public sealed class VariantAttributeValueRequest
{
    public Guid ProductAttributeId { get; init; }
    public Guid? ProductAttributeValueId { get; init; }
    [MaxLength(200)] public string? TextValue { get; init; }
}

public sealed class CreateProductVariantRequest
{
    [Required, MaxLength(150)] public string VariantName { get; init; } = string.Empty;

    /// <summary>Optional; generated from the name when empty (Basmati → BASMATI). Unique within the product.</summary>
    [MaxLength(20)] public string? VariantCode { get; init; }

    [MaxLength(1000)] public string? Description { get; init; }
    [Range(0, 9999)] public int DisplayOrder { get; init; }
    public IReadOnlyList<VariantAttributeValueRequest>? Attributes { get; init; }
}

public sealed class UpdateProductVariantRequest
{
    [Required, MaxLength(150)] public string VariantName { get; init; } = string.Empty;
    [Required, MaxLength(20)] public string VariantCode { get; init; } = string.Empty;
    [MaxLength(1000)] public string? Description { get; init; }
    [Range(0, 9999)] public int DisplayOrder { get; init; }

    /// <summary>The complete set of attribute values; omitted attributes are cleared.</summary>
    public IReadOnlyList<VariantAttributeValueRequest>? Attributes { get; init; }
}

public sealed record VariantAttributeValueResponse(Guid ProductAttributeId, string AttributeCode, string AttributeName, Guid? ProductAttributeValueId, string Value);

public sealed record ProductVariantResponse(
    Guid ProductVariantId,
    Guid ProductId,
    string VariantCode,
    string VariantName,
    string? Description,
    int DisplayOrder,
    bool IsActive,
    IReadOnlyList<VariantAttributeValueResponse> Attributes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <param name="DeactivatedSkuCount">SKUs deactivated together with the variant.</param>
public sealed record VariantActivationResponse(ProductVariantResponse Variant, int DeactivatedSkuCount);

/// <summary>An attribute a product leaves open for its variants, with its allowed values (for dynamic forms).</summary>
public sealed record VariantAttributeDefinition(
    Guid ProductAttributeId,
    string AttributeCode,
    string AttributeName,
    string DataType,
    bool IsVariantDimension,
    bool IsActive,
    IReadOnlyList<ProductAttributeValueResponse> Values);
