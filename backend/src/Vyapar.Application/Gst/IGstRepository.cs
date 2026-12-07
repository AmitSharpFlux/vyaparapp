using Vyapar.Domain.Entities.Gst;
using Vyapar.Domain.Entities.Shops;

namespace Vyapar.Application.Gst;

public sealed record GstSkuData(
    Guid ProductSkuId,
    Guid ProductId,
    bool IsActive,
    IReadOnlyList<ProductTaxConfiguration> TaxConfigurations);

public interface IGstRepository
{
    Task<Shop?> GetShopAsync(Guid shopId, CancellationToken cancellationToken);
    Task<List<GstTaxRate>> GetRatesAsync(Guid shopId, CancellationToken cancellationToken);
    Task<GstTaxRate?> GetRateAsync(Guid shopId, Guid rateId, CancellationToken cancellationToken);
    Task<List<ProductTaxConfiguration>> GetConfigurationsAsync(Guid shopId, Guid? productId, CancellationToken cancellationToken);
    Task<ProductTaxConfiguration?> GetConfigurationAsync(Guid shopId, Guid productId, Guid? productSkuId, CancellationToken cancellationToken);
    Task<bool> ProductExistsAsync(Guid productId, CancellationToken cancellationToken);
    Task<bool> SkuBelongsToProductAsync(Guid productId, Guid productSkuId, CancellationToken cancellationToken);
    Task<IReadOnlyList<GstSkuData>> GetSkuTaxDataAsync(Guid shopId, IReadOnlyCollection<Guid> productSkuIds, CancellationToken cancellationToken);
    void Add(GstTaxRate rate);
    void Add(ProductTaxConfiguration configuration);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
