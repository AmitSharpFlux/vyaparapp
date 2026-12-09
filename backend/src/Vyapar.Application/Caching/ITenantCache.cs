namespace Vyapar.Application.Caching;

/// <summary>
/// Groups of data that are invalidated together. Any saved change to an entity of a region moves that region's
/// version on for the tenant, which makes every cached entry built from it unreachable.
/// </summary>
public enum CacheRegion
{
    /// <summary>Categories, products, attributes, variants, packaging, SKUs, units and product tax settings.</summary>
    Catalogue,

    /// <summary>Price lists and items, customer and customer-type prices, price-list assignments and customers.</summary>
    Pricing,

    /// <summary>Shops, shop settings, payment methods, GST rates and warehouses.</summary>
    Settings,

    /// <summary>Customer types, units, payment methods and GST rates.</summary>
    MasterData,
}

/// <summary>
/// Read-through cache for the current tenant. Keys always start with the tenant (and the shop when
/// <c>perShop</c>), so one business can never read another's entries. Callers must check permissions before calling:
/// a cached value is returned without running the factory. When caching is off, the tenant is not resolved or Redis
/// is unavailable, the factory simply runs.
/// </summary>
public interface ITenantCache
{
    Task<T> GetOrCreateAsync<T>(
        string key,
        IReadOnlyList<CacheRegion> regions,
        bool perShop,
        Func<CancellationToken, Task<T>> factory,
        CancellationToken cancellationToken);
}
