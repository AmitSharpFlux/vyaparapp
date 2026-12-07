namespace Vyapar.Api.Modules.Products.DTOs;

public sealed record ProductListItemResponse(
    Guid ProductId,
    string ProductCode,
    string ProductName,
    string? Brand,
    string? Barcode,
    string? ImageUrl,
    ProductCategorySummary Category,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record ProductResponse(
    Guid ProductId,
    string ProductCode,
    string ProductName,
    string? Brand,
    string? Description,
    string? Barcode,
    string? ImageUrl,
    ProductCategorySummary Category,
    UnitSummary? BaseUnit,
    bool IsActive,
    IReadOnlyList<ProductAttributeAssignmentResponse> Attributes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <param name="Value">The product-level value (list value or text); null when it will be set per variant.</param>
public sealed record ProductAttributeAssignmentResponse(
    Guid ProductAttributeId,
    string AttributeCode,
    string AttributeName,
    string DataType,
    bool IsVariantDimension,
    bool IsAttributeActive,
    Guid? ProductAttributeValueId,
    string? Value);

public sealed record SetActivationRequest(bool IsActive);
