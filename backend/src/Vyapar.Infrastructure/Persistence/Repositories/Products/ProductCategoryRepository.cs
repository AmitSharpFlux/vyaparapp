using Microsoft.EntityFrameworkCore;
using Vyapar.Application.Products;
using Vyapar.Domain.Entities.Products;

namespace Vyapar.Infrastructure.Persistence.Repositories.Products;

public sealed class ProductCategoryRepository(VyaparDbContext db) : IProductCategoryRepository
{
    public Task<List<ProductCategory>> ListAllAsync(CancellationToken cancellationToken) =>
        db.ProductCategories.OrderBy(x => x.DisplayOrder).ThenBy(x => x.NormalizedName).AsNoTracking().ToListAsync(cancellationToken);

    public Task<ProductCategory?> GetAsync(Guid categoryId, CancellationToken cancellationToken) =>
        db.ProductCategories.SingleOrDefaultAsync(x => x.ProductCategoryId == categoryId, cancellationToken);

    public Task<List<ProductCategory>> GetManyAsync(IReadOnlyCollection<Guid> categoryIds, CancellationToken cancellationToken) =>
        db.ProductCategories.Where(x => categoryIds.Contains(x.ProductCategoryId)).ToListAsync(cancellationToken);

    public Task<Dictionary<Guid, int>> CountProductsByCategoryAsync(CancellationToken cancellationToken) =>
        db.Products.GroupBy(x => x.ProductCategoryId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

    public Task<bool> CodeExistsAsync(string categoryCode, Guid? excludeCategoryId, CancellationToken cancellationToken) =>
        db.ProductCategories.AnyAsync(x => x.CategoryCode == categoryCode && x.ProductCategoryId != excludeCategoryId, cancellationToken);

    public Task<bool> SiblingNameExistsAsync(Guid? parentCategoryId, string normalizedName, Guid? excludeCategoryId, CancellationToken cancellationToken) =>
        db.ProductCategories.AnyAsync(
            x => x.ParentCategoryId == parentCategoryId && x.NormalizedName == normalizedName && x.ProductCategoryId != excludeCategoryId,
            cancellationToken);

    public Task<int> CountChildrenAsync(Guid categoryId, CancellationToken cancellationToken) =>
        db.ProductCategories.CountAsync(x => x.ParentCategoryId == categoryId, cancellationToken);

    public Task<int> CountProductsAsync(Guid categoryId, CancellationToken cancellationToken) =>
        db.Products.CountAsync(x => x.ProductCategoryId == categoryId, cancellationToken);

    public void Add(ProductCategory category) => db.ProductCategories.Add(category);

    public void Remove(ProductCategory category) => db.ProductCategories.Remove(category);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => CatalogueChangeSaver.SaveAsync(db, cancellationToken);
}
