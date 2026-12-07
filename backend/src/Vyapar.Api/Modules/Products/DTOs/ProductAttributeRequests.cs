using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Products.DTOs;

public sealed class CreateProductAttributeRequest
{
    [Required, MaxLength(100)] public string AttributeName { get; init; } = string.Empty;

    /// <summary>Optional; generated from the name when empty (e.g. "Pack Type" → pack_type). Cannot change later.</summary>
    [MaxLength(50)] public string? AttributeCode { get; init; }

    /// <summary><c>text</c> or <c>list</c>.</summary>
    [Required] public string DataType { get; init; } = "list";

    [MaxLength(500)] public string? Description { get; init; }
    public bool IsVariantDimension { get; init; }
    [Range(0, 9999)] public int DisplayOrder { get; init; }

    /// <summary>Initial values of a list attribute.</summary>
    public IReadOnlyList<string>? Values { get; init; }
}

public sealed class UpdateProductAttributeRequest
{
    [Required, MaxLength(100)] public string AttributeName { get; init; } = string.Empty;

    /// <summary>Can change only while no product uses the attribute.</summary>
    [Required] public string DataType { get; init; } = "list";

    [MaxLength(500)] public string? Description { get; init; }
    public bool IsVariantDimension { get; init; }
    [Range(0, 9999)] public int DisplayOrder { get; init; }
}

public sealed class ProductAttributeValueRequest
{
    [Required, MaxLength(100)] public string Value { get; init; } = string.Empty;
    [Range(0, 9999)] public int DisplayOrder { get; init; }
    public bool IsActive { get; init; } = true;
}

/// <summary>One attribute for a product: a list value, a text value, or neither (to be set per variant later).</summary>
public sealed class ProductAttributeAssignmentRequest
{
    public Guid ProductAttributeId { get; init; }
    public Guid? ProductAttributeValueId { get; init; }
    [MaxLength(200)] public string? TextValue { get; init; }
}

public sealed class SetProductAttributesRequest
{
    /// <summary>The complete set: attributes not listed are removed from the product.</summary>
    public IReadOnlyList<ProductAttributeAssignmentRequest> Attributes { get; init; } = [];
}

public sealed record ProductAttributeValueResponse(Guid ProductAttributeValueId, string Value, int DisplayOrder, bool IsActive);

/// <param name="ProductCount">Products this attribute is assigned to.</param>
public sealed record ProductAttributeResponse(
    Guid ProductAttributeId,
    string AttributeCode,
    string AttributeName,
    string DataType,
    string? Description,
    bool IsVariantDimension,
    int DisplayOrder,
    bool IsActive,
    IReadOnlyList<ProductAttributeValueResponse> Values,
    int? ProductCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);
