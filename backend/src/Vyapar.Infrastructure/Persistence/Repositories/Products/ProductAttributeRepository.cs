using Microsoft.EntityFrameworkCore;
using Vyapar.Application.Products;
using Vyapar.Domain.Entities.Products;

namespace Vyapar.Infrastructure.Persistence.Repositories.Products;

public sealed class ProductAttributeRepository(VyaparDbContext db) : IProductAttributeRepository
{
    public Task<List<ProductAttribute>> ListAsync(bool includeInactive, CancellationToken cancellationToken) =>
        db.ProductAttributes
            .Where(x => includeInactive || x.IsActive)
            .Include(x => x.Values.OrderBy(v => v.DisplayOrder).ThenBy(v => v.NormalizedValue))
            .OrderBy(x => x.DisplayOrder).ThenBy(x => x.AttributeName)
            .AsNoTracking()
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

    public Task<ProductAttribute?> GetAsync(Guid attributeId, CancellationToken cancellationToken) =>
        db.ProductAttributes.Include(x => x.Values).SingleOrDefaultAsync(x => x.ProductAttributeId == attributeId, cancellationToken);

    public Task<List<ProductAttribute>> GetManyAsync(IReadOnlyCollection<Guid> attributeIds, CancellationToken cancellationToken) =>
        db.ProductAttributes.Include(x => x.Values).Where(x => attributeIds.Contains(x.ProductAttributeId)).AsSplitQuery().ToListAsync(cancellationToken);

    public Task<bool> CodeExistsAsync(string attributeCode, Guid? excludeAttributeId, CancellationToken cancellationToken) =>
        db.ProductAttributes.AnyAsync(x => x.AttributeCode == attributeCode && x.ProductAttributeId != excludeAttributeId, cancellationToken);

    public Task<int> CountProductsUsingAsync(Guid attributeId, CancellationToken cancellationToken) =>
        db.ProductAttributeAssignments.CountAsync(x => x.ProductAttributeId == attributeId, cancellationToken);

    public Task<bool> IsValueInUseAsync(Guid attributeValueId, CancellationToken cancellationToken) =>
        db.ProductAttributeAssignments.AnyAsync(x => x.ProductAttributeValueId == attributeValueId, cancellationToken);

    public void Add(ProductAttribute attribute) => db.ProductAttributes.Add(attribute);

    public void AddValue(ProductAttributeValue value) => db.ProductAttributeValues.Add(value);

    public void RemoveValue(ProductAttributeValue value) => db.ProductAttributeValues.Remove(value);

    public void Remove(ProductAttribute attribute) => db.ProductAttributes.Remove(attribute);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => CatalogueChangeSaver.SaveAsync(db, cancellationToken);
}
