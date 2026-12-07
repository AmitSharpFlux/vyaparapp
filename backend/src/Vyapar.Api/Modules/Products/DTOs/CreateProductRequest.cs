using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Products.DTOs;

/// <summary>Product fields shared by create and update.</summary>
public interface IProductFields
{
    string ProductName { get; }
    string? ProductCode { get; }
    Guid ProductCategoryId { get; }
    Guid? BaseUnitId { get; }
    string? Brand { get; }
    string? Description { get; }
    string? Barcode { get; }
}

public sealed class CreateProductRequest : IProductFields
{
    [Required, MaxLength(200)] public string ProductName { get; init; } = string.Empty;

    /// <summary>Optional; a code such as PRD-000001 is generated when empty.</summary>
    [MaxLength(40)] public string? ProductCode { get; init; }

    public Guid ProductCategoryId { get; init; }

    /// <summary>Unit for stock and pack contents (kg, L, pcs). Required before packaging is configured.</summary>
    public Guid? BaseUnitId { get; init; }

    [MaxLength(100)] public string? Brand { get; init; }
    [MaxLength(2000)] public string? Description { get; init; }
    [MaxLength(48)] public string? Barcode { get; init; }

    /// <summary>Optional attributes to assign at creation.</summary>
    public IReadOnlyList<ProductAttributeAssignmentRequest>? Attributes { get; init; }
}
