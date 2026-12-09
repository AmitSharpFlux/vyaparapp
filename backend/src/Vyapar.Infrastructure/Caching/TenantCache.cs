using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;
using Vyapar.Application.Caching;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Application.Reports;
using Vyapar.Domain.Entities.Background;
using Vyapar.Domain.Entities.Billing;
using Vyapar.Domain.Entities.Customers;
using Vyapar.Domain.Entities.Gst;
using Vyapar.Domain.Entities.Inventory;
using Vyapar.Domain.Entities.Notifications;
using Vyapar.Domain.Entities.Pricing;
using Vyapar.Domain.Entities.Products;
using Vyapar.Domain.Entities.Reports;
using Vyapar.Domain.Entities.Shops;
using Vyapar.Infrastructure.Configuration;

namespace Vyapar.Infrastructure.Caching;

/// <summary>Which cache regions an entity type belongs to. Types not listed are never cached.</summary>
public static class CacheRegions
{
    private static readonly Dictionary<Type, CacheRegion[]> Map = new()
    {
        [typeof(ProductCategory)] = [CacheRegion.Catalogue],
        [typeof(Product)] = [CacheRegion.Catalogue],
        [typeof(ProductAttribute)] = [CacheRegion.Catalogue],
        [typeof(ProductAttributeValue)] = [CacheRegion.Catalogue],
        [typeof(ProductAttributeAssignment)] = [CacheRegion.Catalogue],
        [typeof(ProductVariant)] = [CacheRegion.Catalogue],
        [typeof(ProductVariantAttributeValue)] = [CacheRegion.Catalogue],
        [typeof(ProductPackagingOption)] = [CacheRegion.Catalogue],
        [typeof(ProductSku)] = [CacheRegion.Catalogue],
        [typeof(MeasurementUnit)] = [CacheRegion.Catalogue, CacheRegion.MasterData],
        [typeof(UnitConversion)] = [CacheRegion.Catalogue, CacheRegion.MasterData],
        [typeof(ProductTaxConfiguration)] = [CacheRegion.Catalogue, CacheRegion.Settings],
        [typeof(PriceList)] = [CacheRegion.Pricing],
        [typeof(PriceListItem)] = [CacheRegion.Pricing],
        [typeof(CustomerSkuPrice)] = [CacheRegion.Pricing],
        [typeof(CustomerTypeSkuPrice)] = [CacheRegion.Pricing],
        [typeof(CustomerPriceListAssignment)] = [CacheRegion.Pricing],
        [typeof(Customer)] = [CacheRegion.Pricing],
        [typeof(CustomerShopMapping)] = [CacheRegion.Pricing],
        [typeof(CustomerType)] = [CacheRegion.Pricing, CacheRegion.MasterData],
        [typeof(Shop)] = [CacheRegion.Settings],
        [typeof(ShopSetting)] = [CacheRegion.Settings, CacheRegion.Pricing],
        [typeof(PaymentMethod)] = [CacheRegion.Settings, CacheRegion.MasterData],
        [typeof(GstTaxRate)] = [CacheRegion.Settings, CacheRegion.MasterData],
        [typeof(Warehouse)] = [CacheRegion.Settings],
    };

    public static IReadOnlyList<CacheRegion> Of(Type entityType) => Map.TryGetValue(entityType, out var regions) ? regions : [];
}

/// <summary>Version tokens per (region, tenant). A random token: moving it on orphans every entry built from the old one.</summary>
public sealed class TenantCacheVersions(ICacheService cache, IOptions<CachingOptions> options)
{
    private readonly Dictionary<(CacheRegion, Guid), string> current = [];

    public static string Key(CacheRegion region, Guid tenantId) => $"cache:version:{region.ToString().ToLowerInvariant()}:{tenantId:N}";

    public async Task<string> GetAsync(CacheRegion region, Guid tenantId, CancellationToken cancellationToken)
    {
        if (current.TryGetValue((region, tenantId), out var known)) return known;
        var token = await cache.GetAsync<string>(Key(region, tenantId), cancellationToken);
        if (string.IsNullOrEmpty(token))
        {
            token = Guid.NewGuid().ToString("N")[..12];
            await cache.SetAsync(Key(region, tenantId), token, Lifetime, cancellationToken);
        }

        current[(region, tenantId)] = token;
        return token;
    }

    public async Task BumpAsync(CacheRegion region, Guid tenantId, CancellationToken cancellationToken)
    {
        current.Remove((region, tenantId));
        await cache.SetAsync(Key(region, tenantId), Guid.NewGuid().ToString("N")[..12], Lifetime, cancellationToken);
    }

    private TimeSpan Lifetime => TimeSpan.FromHours(Math.Max(1, options.Value.VersionLifetimeHours));
}

public sealed class TenantCache(
    ICacheService cache,
    TenantCacheVersions versions,
    CacheAvailability availability,
    ITenantContext tenant,
    IOptions<CachingOptions> options) : ITenantCache
{
    public async Task<T> GetOrCreateAsync<T>(
        string key,
        IReadOnlyList<CacheRegion> regions,
        bool perShop,
        Func<CancellationToken, Task<T>> factory,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(regions);
        ArgumentNullException.ThrowIfNull(factory);
        if (!options.Value.Enabled || !availability.IsAvailable || tenant.CurrentTenantId is not Guid tenantId
            || (perShop && tenant.CurrentShopId is null) || regions.Count == 0)
        {
            return await factory(cancellationToken);
        }

        var tokens = new List<string>(regions.Count);
        foreach (var region in regions.Distinct().OrderBy(x => x)) tokens.Add(await versions.GetAsync(region, tenantId, cancellationToken));
        var scope = perShop ? tenant.CurrentShopId!.Value.ToString("N") : "all";
        var fullKey = $"data:{tenantId:N}:{scope}:{string.Join('.', tokens)}:{key}";

        var hit = await cache.GetAsync<CacheEnvelope<T>>(fullKey, cancellationToken);
        if (hit is not null) return hit.Value;

        var value = await factory(cancellationToken);
        var lifetime = regions.Select(r => options.Value.LifetimeOf(r.ToString())).Min();
        await cache.SetAsync(fullKey, new CacheEnvelope<T>(value), lifetime, cancellationToken);
        return value;
    }

    /// <summary>Wraps the value so that a cached null or default is told apart from a miss.</summary>
    public sealed record CacheEnvelope<TValue>(TValue Value);
}

/// <summary>
/// Invalidates caches when data changes. On SaveChanges it collects the tenant (and shop) of every changed row; once
/// the transaction commits (or straight away without one) it moves on the dashboard generation of each shop and the
/// version of each affected region, so a reader can never cache pre-commit data under the new version. On rollback
/// nothing is invalidated. Tenant-level rows (customers, products) count against the current shop for the dashboard.
/// </summary>
public sealed class CacheInvalidationInterceptor(IReportCacheVersion reportVersions, TenantCacheVersions regionVersions, ITenantContext tenant)
    : SaveChangesInterceptor, IDbTransactionInterceptor
{
    private readonly HashSet<(Guid TenantId, Guid ShopId)> shops = [];
    private readonly HashSet<(CacheRegion Region, Guid TenantId)> regions = [];

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (eventData.Context is DbContext context) Collect(context);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (eventData.Context is DbContext context) Collect(context);
        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (eventData.Context?.Database.CurrentTransaction is null) await FlushAsync(cancellationToken);
        return result;
    }

    public async Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default) =>
        await FlushAsync(cancellationToken);

    public void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData) => Clear();

    public Task TransactionRolledBackAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        Clear();
        return Task.CompletedTask;
    }

    private void Clear()
    {
        shops.Clear();
        regions.Clear();
    }

    private void Collect(DbContext context)
    {
        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;
            if (entry.Entity is ReportExport or OutboxMessage or Notification or NotificationPreference or EmailMessage or ScheduledJobRun or WorkerInstance) continue;
            var tenantId = entry.Metadata.FindProperty("TenantId") is { } t ? entry.Property(t.Name).CurrentValue as Guid? : null;
            if (tenantId is null) continue;
            var shopId = entry.Metadata.FindProperty("ShopId") is { } s ? entry.Property(s.Name).CurrentValue as Guid? : tenant.CurrentShopId;
            if (shopId is Guid shop) shops.Add((tenantId.Value, shop));
            foreach (var region in CacheRegions.Of(entry.Metadata.ClrType)) regions.Add((region, tenantId.Value));
        }
    }

    private async Task FlushAsync(CancellationToken cancellationToken)
    {
        if (shops.Count == 0 && regions.Count == 0) return;
        var changedShops = shops.ToList();
        var changedRegions = regions.ToList();
        Clear();
        foreach (var (tenantId, shopId) in changedShops) await reportVersions.BumpAsync(tenantId, shopId, cancellationToken);
        foreach (var (region, tenantId) in changedRegions) await regionVersions.BumpAsync(region, tenantId, cancellationToken);
    }
}
