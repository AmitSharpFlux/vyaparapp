using Vyapar.Domain.Entities.Products;

namespace Vyapar.Application.Products;

public interface IProductPackagingRepository
{
    /// <summary>Untracked packaging options of a product with their units and inner packs.</summary>
    Task<List<ProductPackagingOption>> ListAsync(Guid productId, CancellationToken cancellationToken);

    /// <summary>Every packaging option of the business, untracked, with units (for conversion-change checks).</summary>
    Task<List<ProductPackagingOption>> ListAllAsync(CancellationToken cancellationToken);

    /// <summary>Tracked option with units and inner pack.</summary>
    Task<ProductPackagingOption?> GetAsync(Guid packagingOptionId, CancellationToken cancellationToken);

    Task<int> CountSkusUsingAsync(Guid packagingOptionId, CancellationToken cancellationToken);
    Task<bool> IsUsedAsInnerAsync(Guid packagingOptionId, CancellationToken cancellationToken);
    Task<bool> AnyForProductAsync(Guid productId, CancellationToken cancellationToken);

    void Add(ProductPackagingOption packaging);
    void Remove(ProductPackagingOption packaging);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
