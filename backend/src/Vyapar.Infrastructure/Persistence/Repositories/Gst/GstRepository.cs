using Microsoft.EntityFrameworkCore;
using Vyapar.Application.Gst;
using Vyapar.Domain.Entities.Gst;
using Vyapar.Domain.Entities.Shops;

namespace Vyapar.Infrastructure.Persistence.Repositories.Gst;

public sealed class GstRepository(VyaparDbContext db) : IGstRepository
{
    public Task<Shop?> GetShopAsync(Guid shopId, CancellationToken cancellationToken) =>
        db.Shops.Include(x => x.Setting).SingleOrDefaultAsync(x => x.ShopId == shopId, cancellationToken);

    public Task<List<GstTaxRate>> GetRatesAsync(Guid shopId, CancellationToken cancellationToken) =>
        db.GstTaxRates.Where(x => x.ShopId == shopId)
            .OrderBy(x => x.RateCode).ThenByDescending(x => x.EffectiveFrom)
            .ToListAsync(cancellationToken);

    public Task<GstTaxRate?> GetRateAsync(Guid shopId, Guid rateId, CancellationToken cancellationToken) =>
        db.GstTaxRates.SingleOrDefaultAsync(x => x.ShopId == shopId && x.GstTaxRateId == rateId, cancellationToken);

    public Task<List<ProductTaxConfiguration>> GetConfigurationsAsync(Guid shopId, Guid? productId, CancellationToken cancellationToken) =>
        db.ProductTaxConfigurations.Include(x => x.GstTaxRate)
            .Where(x => x.ShopId == shopId && (productId == null || x.ProductId == productId))
            .OrderBy(x => x.ProductId).ThenBy(x => x.ProductSkuId)
            .ToListAsync(cancellationToken);

    public Task<ProductTaxConfiguration?> GetConfigurationAsync(Guid shopId, Guid productId, Guid? productSkuId, CancellationToken cancellationToken) =>
        db.ProductTaxConfigurations.SingleOrDefaultAsync(
            x => x.ShopId == shopId && x.ProductId == productId && x.ProductSkuId == productSkuId,
            cancellationToken);

    public Task<bool> ProductExistsAsync(Guid productId, CancellationToken cancellationToken) =>
        db.Products.AnyAsync(x => x.ProductId == productId, cancellationToken);

    public Task<bool> SkuBelongsToProductAsync(Guid productId, Guid productSkuId, CancellationToken cancellationToken) =>
        db.ProductSkus.AnyAsync(x => x.ProductId == productId && x.ProductSkuId == productSkuId, cancellationToken);

    public async Task<IReadOnlyList<GstSkuData>> GetSkuTaxDataAsync(
        Guid shopId,
        IReadOnlyCollection<Guid> productSkuIds,
        CancellationToken cancellationToken)
    {
        var skus = await db.ProductSkus
            .Where(x => productSkuIds.Contains(x.ProductSkuId))
            .Select(x => new { x.ProductSkuId, x.ProductId, x.IsActive })
            .ToListAsync(cancellationToken);
        var productIds = skus.Select(x => x.ProductId).Distinct().ToList();
        var configurations = await db.ProductTaxConfigurations
            .Include(x => x.GstTaxRate)
            .Where(x => x.ShopId == shopId && productIds.Contains(x.ProductId)
                && (x.ProductSkuId == null || productSkuIds.Contains(x.ProductSkuId.Value)))
            .ToListAsync(cancellationToken);
        return skus.Select(sku => new GstSkuData(
            sku.ProductSkuId,
            sku.ProductId,
            sku.IsActive,
            configurations.Where(configuration =>
                configuration.ProductId == sku.ProductId
                && (configuration.ProductSkuId is null || configuration.ProductSkuId == sku.ProductSkuId)).ToList()))
            .ToList();
    }

    public void Add(GstTaxRate rate) => db.GstTaxRates.Add(rate);

    public void Add(ProductTaxConfiguration configuration) => db.ProductTaxConfigurations.Add(configuration);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
