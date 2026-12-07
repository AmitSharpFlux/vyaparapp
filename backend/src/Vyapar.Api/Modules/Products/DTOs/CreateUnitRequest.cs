using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Products.DTOs;

/// <summary>A business-specific unit. Code and category cannot change later.</summary>
public sealed class CreateUnitRequest
{
    /// <summary>Lower-case letters, digits or '_' (e.g. crate, sack_50).</summary>
    [Required, MaxLength(20)] public string UnitCode { get; init; } = string.Empty;
    [Required, MaxLength(50)] public string UnitName { get; init; } = string.Empty;
    [Required, MaxLength(20)] public string Symbol { get; init; } = string.Empty;

    /// <summary><c>weight</c>, <c>volume</c>, <c>count</c> or <c>length</c>.</summary>
    [Required] public string UnitCategory { get; init; } = string.Empty;

    public bool AllowsDecimal { get; init; }
    [Range(0, 9999)] public int DisplayOrder { get; init; }
}

public sealed class UpdateUnitRequest
{
    [Required, MaxLength(50)] public string UnitName { get; init; } = string.Empty;
    [Required, MaxLength(20)] public string Symbol { get; init; } = string.Empty;

    /// <summary>Can change only while no product or packaging uses the unit.</summary>
    public bool AllowsDecimal { get; init; }

    [Range(0, 9999)] public int DisplayOrder { get; init; }
}

/// <summary>"1 From = Factor To", e.g. 1 crate = 24 pcs.</summary>
public sealed class CreateUnitConversionRequest
{
    public Guid FromUnitId { get; init; }
    public Guid ToUnitId { get; init; }
    public decimal Factor { get; init; }
}

public sealed record UnitSummary(Guid MeasurementUnitId, string UnitCode, string UnitName, string Symbol, string UnitCategory, bool AllowsDecimal);

public sealed record UnitResponse(
    Guid MeasurementUnitId,
    string UnitCode,
    string UnitName,
    string Symbol,
    string UnitCategory,
    bool AllowsDecimal,
    bool IsSystemUnit,
    int DisplayOrder,
    bool IsActive);

public sealed record UnitConversionResponse(Guid UnitConversionId, UnitSummary FromUnit, UnitSummary ToUnit, string UnitCategory, decimal Factor, bool IsSystemConversion, string Description);

public sealed record UnitConversionResult(decimal Quantity, UnitSummary FromUnit, decimal ConvertedQuantity, UnitSummary ToUnit, decimal Factor);
