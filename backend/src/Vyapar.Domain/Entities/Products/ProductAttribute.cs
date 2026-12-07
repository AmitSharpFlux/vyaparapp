using System.Diagnostics.CodeAnalysis;
using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Products;

/// <summary>How an attribute's values are entered.</summary>
public static class ProductAttributeDataTypes
{
    /// <summary>Free text (e.g. Origin: "Punjab").</summary>
    public const string Text = "text";

    /// <summary>One of the attribute's predefined values (e.g. Grade: Premium / Standard).</summary>
    public const string List = "list";

    public static readonly IReadOnlyList<string> All = [Text, List];
}

/// <summary>
/// A configurable product characteristic (Variety, Grade, Origin, Colour…) defined per business, so new
/// characteristics never need a schema change.
/// </summary>
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "Catalogue domain term (product_attributes), not a .NET attribute.")]
public sealed class ProductAttribute : ITenantOwnedEntity
{
    public Guid ProductAttributeId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }

    /// <summary>Lower-case snake_case code, unique within the business.</summary>
    public required string AttributeCode { get; set; }

    public required string AttributeName { get; set; }
    public string? Description { get; set; }

    /// <summary><see cref="ProductAttributeDataTypes"/>.</summary>
    public required string DataType { get; set; }

    /// <summary>Marks attributes intended to distinguish variants (used by the variant module).</summary>
    public bool IsVariantDimension { get; set; }

    public int DisplayOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<ProductAttributeValue> Values { get; } = [];
}

/// <summary>A predefined value of a list attribute.</summary>
public sealed class ProductAttributeValue : ITenantOwnedEntity
{
    public Guid ProductAttributeValueId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ProductAttributeId { get; set; }
    public required string Value { get; set; }
    public required string NormalizedValue { get; set; }
    public int DisplayOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// An attribute that applies to a product, optionally with a product-level value (list value or text).
/// Without a value, the attribute is expected to be set per variant later.
/// </summary>
public sealed class ProductAttributeAssignment : ITenantOwnedEntity
{
    public Guid ProductAttributeAssignmentId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ProductId { get; set; }
    public Guid ProductAttributeId { get; set; }
    public Guid? ProductAttributeValueId { get; set; }
    public string? TextValue { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ProductAttribute Attribute { get; set; } = null!;
    public ProductAttributeValue? AttributeValue { get; set; }
}
