using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Products.DTOs;

/// <summary>Moving a category (changing its parent) moves its whole subtree; cycles and over-deep trees are rejected.</summary>
public sealed class UpdateProductCategoryRequest
{
    [Required, MaxLength(150)] public string CategoryName { get; init; } = string.Empty;
    [Required, MaxLength(40)] public string CategoryCode { get; init; } = string.Empty;
    [MaxLength(1000)] public string? Description { get; init; }
    public Guid? ParentCategoryId { get; init; }
    [Range(0, 9999)] public int DisplayOrder { get; init; }
}
