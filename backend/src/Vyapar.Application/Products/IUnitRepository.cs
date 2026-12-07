using Vyapar.Domain.Entities.Products;

namespace Vyapar.Application.Products;

/// <summary>System units and conversions plus the current business's own (tenant scope from the DbContext and RLS).</summary>
public interface IUnitRepository
{
    Task<List<MeasurementUnit>> ListUnitsAsync(bool includeInactive, CancellationToken cancellationToken);
    Task<MeasurementUnit?> GetUnitAsync(Guid unitId, CancellationToken cancellationToken);

    /// <summary>True if a system unit or one of the business's units has this code.</summary>
    Task<bool> UnitCodeExistsAsync(string unitCode, Guid? excludeUnitId, CancellationToken cancellationToken);

    /// <summary>True if a product uses the unit as its base unit or a packaging option uses it.</summary>
    Task<bool> IsUnitUsedAsync(Guid unitId, CancellationToken cancellationToken);

    Task<List<UnitConversion>> ListConversionsAsync(CancellationToken cancellationToken);
    Task<UnitConversion?> GetConversionAsync(Guid conversionId, CancellationToken cancellationToken);

    void AddUnit(MeasurementUnit unit);
    void AddConversion(UnitConversion conversion);
    void RemoveConversion(UnitConversion conversion);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
