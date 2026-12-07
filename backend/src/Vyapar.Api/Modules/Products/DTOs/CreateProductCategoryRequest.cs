using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Products.DTOs;

public sealed class CreateProductCategoryRequest
{
    [Required, MaxLength(150)] public string CategoryName { get; init; } = string.Empty;

    /// <summary>Optional; generated from the name when empty (e.g. "Basmati Rice" → BASMATI-RICE).</summary>
    [MaxLength(40)] public string? CategoryCode { get; init; }

    [MaxLength(1000)] public string? Description { get; init; }

    /// <summary>Null for a top-level category.</summary>
    public Guid? ParentCategoryId { get; init; }

    [Range(0, 9999)] public int DisplayOrder { get; init; }
}
