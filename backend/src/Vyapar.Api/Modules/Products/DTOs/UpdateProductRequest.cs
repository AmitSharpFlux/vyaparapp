using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Products.DTOs;

public sealed class UpdateProductRequest : IProductFields
{
    [Required, MaxLength(200)] public string ProductName { get; init; } = string.Empty;
    [Required, MaxLength(40)] public string? ProductCode { get; init; }
    public Guid ProductCategoryId { get; init; }

    /// <summary>Cannot change once packaging options exist (their contents are in this unit).</summary>
    public Guid? BaseUnitId { get; init; }

    [MaxLength(100)] public string? Brand { get; init; }
    [MaxLength(2000)] public string? Description { get; init; }
    [MaxLength(48)] public string? Barcode { get; init; }
}
