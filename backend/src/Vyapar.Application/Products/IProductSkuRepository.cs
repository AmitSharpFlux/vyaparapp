using Vyapar.Domain.Entities.Products;

namespace Vyapar.Application.Products;

/// <param name="Term">Contains-match on the SKU code, or an exact barcode.</param>
public sealed record ProductSkuSearchCriteria(string? Term, Guid? ProductId, Guid? VariantId, bool? IsActive, int Page, int PageSize);

public interface IProductSkuRepository
{
    Task<(List<ProductSku> Items, int TotalCount)> SearchAsync(ProductSkuSearchCriteria criteria, CancellationToken cancellationToken);

    /// <summary>Untracked SKUs of a product with product, variant and packaging details.</summary>
    Task<List<ProductSku>> ListForProductAsync(Guid productId, CancellationToken cancellationToken);

    /// <summary>Tracked SKU with product, variant and packaging details.</summary>
    Task<ProductSku?> GetAsync(Guid skuId, CancellationToken cancellationToken);

    /// <summary>Tracked SKUs of a variant (e.g. to deactivate them with the variant).</summary>
    Task<List<ProductSku>> ListForVariantAsync(Guid variantId, CancellationToken cancellationToken);

    /// <summary>SKUs whose code equals <paramref name="term"/> (case-insensitive) or whose barcode equals it.</summary>
    Task<List<ProductSku>> FindExactAsync(string term, bool includeInactive, CancellationToken cancellationToken);

    /// <summary>
    /// SKUs where every token matches the product name or code, variant name or code, packaging name or SKU code.
    /// </summary>
    Task<List<ProductSku>> MatchAsync(IReadOnlyList<string> tokens, bool includeInactive, int limit, CancellationToken cancellationToken);

    Task<bool> CodeExistsAsync(string skuCode, Guid? excludeSkuId, CancellationToken cancellationToken);

    /// <summary>True if another SKU or any product already uses the barcode.</summary>
    Task<bool> BarcodeInUseAsync(string barcode, Guid? excludeSkuId, CancellationToken cancellationToken);

    Task<bool> CombinationExistsAsync(Guid productId, Guid? variantId, Guid packagingOptionId, CancellationToken cancellationToken);

    void Add(ProductSku sku);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
