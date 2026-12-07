namespace Vyapar.Domain.Entities.Products;

/// <summary>Kinds of quantity. Conversions only exist between units of the same category.</summary>
public static class UnitCategories
{
    public const string Weight = "weight";
    public const string Volume = "volume";
    public const string Count = "count";
    public const string Length = "length";

    public static readonly IReadOnlyList<string> All = [Weight, Volume, Count, Length];
}

/// <summary>
/// A measurement or selling unit (kg, L, piece, bag…). System units have no tenant and are shared by every
/// business; businesses can add their own. Not <c>ITenantOwnedEntity</c> because system rows have no tenant.
/// </summary>
public sealed class MeasurementUnit
{
    public Guid MeasurementUnitId { get; set; } = Guid.CreateVersion7();

    /// <summary>Null for system units.</summary>
    public Guid? TenantId { get; set; }

    /// <summary>Lower-case code, unique across system units and the business's own units.</summary>
    public required string UnitCode { get; set; }

    public required string UnitName { get; set; }
    public required string Symbol { get; set; }

    /// <summary><see cref="UnitCategories"/>.</summary>
    public required string UnitCategory { get; set; }

    /// <summary>Whether quantities in this unit may have decimals (1.25 kg yes, 1.5 bottles no).</summary>
    public bool AllowsDecimal { get; set; }

    public int DisplayOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public bool IsSystemUnit => TenantId is null;
}

/// <summary>
/// "1 <see cref="FromUnitId"/> = <see cref="Factor"/> <see cref="ToUnitId"/>" (e.g. 1 kg = 1000 g). Conversions
/// are data, chained and inverted at runtime; both units must share <see cref="UnitCategory"/> (enforced by
/// composite foreign keys).
/// </summary>
public sealed class UnitConversion
{
    public Guid UnitConversionId { get; set; } = Guid.CreateVersion7();

    /// <summary>Null for system conversions.</summary>
    public Guid? TenantId { get; set; }

    public Guid FromUnitId { get; set; }
    public Guid ToUnitId { get; set; }
    public required string UnitCategory { get; set; }
    public decimal Factor { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public bool IsSystemConversion => TenantId is null;
}
