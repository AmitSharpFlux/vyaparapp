using Vyapar.Domain.Entities.Products;

namespace Vyapar.Application.Products;

public enum ProductSortField
{
    Name,
    Code,
    CreatedAt,
}

/// <param name="Term">Matches product name or code (contains), or the exact barcode.</param>
/// <param name="CategoryIds">Products in any of these categories; null for all.</param>
public sealed record ProductSearchCriteria(
    string? Term,
    IReadOnlyCollection<Guid>? CategoryIds,
    bool? IsActive,
    ProductSortField SortBy,
    bool Descending,
    int Page,
    int PageSize);

/// <summary>Product persistence for the current business.</summary>
public interface IProductRepository
{
    Task<(List<Product> Items, int TotalCount)> SearchAsync(ProductSearchCriteria criteria, CancellationToken cancellationToken);

    /// <summary>Tracked product with its category; with details also its attribute assignments.</summary>
    Task<Product?> GetAsync(Guid productId, bool includeDetails, CancellationToken cancellationToken);

    Task<bool> CodeExistsAsync(string productCode, Guid? excludeProductId, CancellationToken cancellationToken);
    Task<bool> BarcodeExistsAsync(string barcode, Guid? excludeProductId, CancellationToken cancellationToken);

    /// <summary>Atomically reserves the next product number of the business.</summary>
    Task<long> ReserveProductNumberAsync(CancellationToken cancellationToken);

    void Add(Product product);
    void AddAssignment(ProductAttributeAssignment assignment);
    void RemoveAssignment(ProductAttributeAssignment assignment);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
