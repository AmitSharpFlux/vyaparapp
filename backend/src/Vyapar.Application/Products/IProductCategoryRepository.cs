using Vyapar.Domain.Entities.Products;

namespace Vyapar.Application.Products;

/// <summary>Category persistence for the current business (tenant scope comes from the DbContext and RLS).</summary>
public interface IProductCategoryRepository
{
    /// <summary>All categories of the business, untracked; small enough to build trees in memory.</summary>
    Task<List<ProductCategory>> ListAllAsync(CancellationToken cancellationToken);

    Task<ProductCategory?> GetAsync(Guid categoryId, CancellationToken cancellationToken);

    /// <summary>Tracked categories, for cascading changes (e.g. deactivating a subtree).</summary>
    Task<List<ProductCategory>> GetManyAsync(IReadOnlyCollection<Guid> categoryIds, CancellationToken cancellationToken);

    /// <summary>Number of products directly in each category that has any.</summary>
    Task<Dictionary<Guid, int>> CountProductsByCategoryAsync(CancellationToken cancellationToken);

    Task<bool> CodeExistsAsync(string categoryCode, Guid? excludeCategoryId, CancellationToken cancellationToken);
    Task<bool> SiblingNameExistsAsync(Guid? parentCategoryId, string normalizedName, Guid? excludeCategoryId, CancellationToken cancellationToken);
    Task<int> CountChildrenAsync(Guid categoryId, CancellationToken cancellationToken);
    Task<int> CountProductsAsync(Guid categoryId, CancellationToken cancellationToken);

    void Add(ProductCategory category);
    void Remove(ProductCategory category);

    /// <summary>Saves; a unique-constraint race surfaces as a 409 business-rule violation.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
