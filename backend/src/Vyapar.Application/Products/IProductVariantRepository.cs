using Vyapar.Domain.Entities.Products;

namespace Vyapar.Application.Products;

public interface IProductVariantRepository
{
    /// <summary>Untracked variants of a product with their attribute values.</summary>
    Task<List<ProductVariant>> ListAsync(Guid productId, bool includeInactive, CancellationToken cancellationToken);

    /// <summary>Tracked variant with attribute values.</summary>
    Task<ProductVariant?> GetAsync(Guid variantId, CancellationToken cancellationToken);

    Task<int> CountAsync(Guid productId, bool activeOnly, CancellationToken cancellationToken);
    Task<bool> CodeExistsAsync(Guid productId, string variantCode, Guid? excludeVariantId, CancellationToken cancellationToken);
    Task<bool> NameExistsAsync(Guid productId, string normalizedName, Guid? excludeVariantId, CancellationToken cancellationToken);

    /// <summary>True if any variant of the product has a value for the attribute.</summary>
    Task<bool> IsAttributeUsedAsync(Guid productId, Guid attributeId, CancellationToken cancellationToken);

    void Add(ProductVariant variant);
    void AddAttributeValue(ProductVariantAttributeValue value);
    void RemoveAttributeValue(ProductVariantAttributeValue value);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
