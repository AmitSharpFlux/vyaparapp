using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Products.DTOs;

public sealed class ProductSearchRequest
{
    /// <summary>Matches product name or code (contains), or an exact barcode.</summary>
    [MaxLength(100)] public string? Search { get; init; }

    public Guid? CategoryId { get; init; }

    /// <summary>With <see cref="CategoryId"/>: also list products of all its subcategories (default).</summary>
    public bool IncludeSubcategories { get; init; } = true;

    public bool? IsActive { get; init; }

    /// <summary><c>name</c> (default), <c>code</c> or <c>createdAt</c>.</summary>
    [RegularExpression("^(name|code|createdAt)$")] public string SortBy { get; init; } = "name";

    [RegularExpression("^(asc|desc)$")] public string SortDirection { get; init; } = "asc";
    [Range(1, int.MaxValue)] public int Page { get; init; } = 1;
    [Range(1, 100)] public int PageSize { get; init; } = 20;
}
