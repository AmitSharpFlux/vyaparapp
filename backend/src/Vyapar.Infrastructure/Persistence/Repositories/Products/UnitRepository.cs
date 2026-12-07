using Microsoft.EntityFrameworkCore;
using Vyapar.Application.Products;
using Vyapar.Domain.Entities.Products;

namespace Vyapar.Infrastructure.Persistence.Repositories.Products;

public sealed class UnitRepository(VyaparDbContext db) : IUnitRepository
{
    public Task<List<MeasurementUnit>> ListUnitsAsync(bool includeInactive, CancellationToken cancellationToken) =>
        db.MeasurementUnits.Where(x => includeInactive || x.IsActive)
            .OrderBy(x => x.UnitCategory).ThenBy(x => x.DisplayOrder).ThenBy(x => x.UnitName)
            .AsNoTracking().ToListAsync(cancellationToken);

    public Task<MeasurementUnit?> GetUnitAsync(Guid unitId, CancellationToken cancellationToken) =>
        db.MeasurementUnits.SingleOrDefaultAsync(x => x.MeasurementUnitId == unitId, cancellationToken);

    public Task<bool> UnitCodeExistsAsync(string unitCode, Guid? excludeUnitId, CancellationToken cancellationToken) =>
        db.MeasurementUnits.AnyAsync(x => x.UnitCode == unitCode && x.MeasurementUnitId != excludeUnitId, cancellationToken);

    public async Task<bool> IsUnitUsedAsync(Guid unitId, CancellationToken cancellationToken) =>
        await db.Products.AnyAsync(x => x.BaseUnitId == unitId, cancellationToken)
        || await db.ProductPackagingOptions.AnyAsync(x => x.SellingUnitId == unitId || x.PackUnitId == unitId, cancellationToken);

    public Task<List<UnitConversion>> ListConversionsAsync(CancellationToken cancellationToken) =>
        db.UnitConversions.OrderBy(x => x.UnitCategory).ThenBy(x => x.CreatedAt).AsNoTracking().ToListAsync(cancellationToken);

    public Task<UnitConversion?> GetConversionAsync(Guid conversionId, CancellationToken cancellationToken) =>
        db.UnitConversions.SingleOrDefaultAsync(x => x.UnitConversionId == conversionId, cancellationToken);

    public void AddUnit(MeasurementUnit unit) => db.MeasurementUnits.Add(unit);

    public void AddConversion(UnitConversion conversion) => db.UnitConversions.Add(conversion);

    public void RemoveConversion(UnitConversion conversion) => db.UnitConversions.Remove(conversion);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => CatalogueChangeSaver.SaveAsync(db, cancellationToken);
}
