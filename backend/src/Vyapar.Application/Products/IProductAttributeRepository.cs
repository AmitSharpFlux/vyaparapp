using Vyapar.Domain.Entities.Products;

namespace Vyapar.Application.Products;

/// <summary>Attribute definitions and their values for the current business.</summary>
public interface IProductAttributeRepository
{
    /// <summary>Untracked attributes with values, ordered for display.</summary>
    Task<List<ProductAttribute>> ListAsync(bool includeInactive, CancellationToken cancellationToken);

    /// <summary>Tracked attribute with its values.</summary>
    Task<ProductAttribute?> GetAsync(Guid attributeId, CancellationToken cancellationToken);

    Task<List<ProductAttribute>> GetManyAsync(IReadOnlyCollection<Guid> attributeIds, CancellationToken cancellationToken);
    Task<bool> CodeExistsAsync(string attributeCode, Guid? excludeAttributeId, CancellationToken cancellationToken);
    Task<int> CountProductsUsingAsync(Guid attributeId, CancellationToken cancellationToken);
    Task<bool> IsValueInUseAsync(Guid attributeValueId, CancellationToken cancellationToken);

    void Add(ProductAttribute attribute);
    void AddValue(ProductAttributeValue value);
    void RemoveValue(ProductAttributeValue value);
    void Remove(ProductAttribute attribute);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
