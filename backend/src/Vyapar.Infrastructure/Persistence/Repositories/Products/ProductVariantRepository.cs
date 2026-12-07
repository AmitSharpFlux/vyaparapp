using Microsoft.EntityFrameworkCore;
using Vyapar.Application.Products;
using Vyapar.Domain.Entities.Products;

namespace Vyapar.Infrastructure.Persistence.Repositories.Products;

public sealed class ProductVariantRepository(VyaparDbContext db) : IProductVariantRepository
{
    public Task<List<ProductVariant>> ListAsync(Guid productId, bool includeInactive, CancellationToken cancellationToken) =>
        WithValues()
            .Where(x => x.ProductId == productId && (includeInactive || x.IsActive))
            .OrderBy(x => x.DisplayOrder).ThenBy(x => x.NormalizedName)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

    public Task<ProductVariant?> GetAsync(Guid variantId, CancellationToken cancellationToken) =>
        WithValues().SingleOrDefaultAsync(x => x.ProductVariantId == variantId, cancellationToken);

    public Task<int> CountAsync(Guid productId, bool activeOnly, CancellationToken cancellationToken) =>
        db.ProductVariants.CountAsync(x => x.ProductId == productId && (!activeOnly || x.IsActive), cancellationToken);

    public Task<bool> CodeExistsAsync(Guid productId, string variantCode, Guid? excludeVariantId, CancellationToken cancellationToken) =>
        db.ProductVariants.AnyAsync(x => x.ProductId == productId && x.VariantCode == variantCode && x.ProductVariantId != excludeVariantId, cancellationToken);

    public Task<bool> NameExistsAsync(Guid productId, string normalizedName, Guid? excludeVariantId, CancellationToken cancellationToken) =>
        db.ProductVariants.AnyAsync(x => x.ProductId == productId && x.NormalizedName == normalizedName && x.ProductVariantId != excludeVariantId, cancellationToken);

    public Task<bool> IsAttributeUsedAsync(Guid productId, Guid attributeId, CancellationToken cancellationToken) =>
        db.ProductVariantAttributeValues.AnyAsync(x => x.ProductId == productId && x.ProductAttributeId == attributeId, cancellationToken);

    public void Add(ProductVariant variant) => db.ProductVariants.Add(variant);

    public void AddAttributeValue(ProductVariantAttributeValue value) => db.ProductVariantAttributeValues.Add(value);

    public void RemoveAttributeValue(ProductVariantAttributeValue value) => db.ProductVariantAttributeValues.Remove(value);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => CatalogueChangeSaver.SaveAsync(db, cancellationToken);

    private IQueryable<ProductVariant> WithValues() =>
        db.ProductVariants
            .Include(x => x.AttributeValues).ThenInclude(v => v.Attribute)
            .Include(x => x.AttributeValues).ThenInclude(v => v.AttributeValue)
            .AsSplitQuery();
}
