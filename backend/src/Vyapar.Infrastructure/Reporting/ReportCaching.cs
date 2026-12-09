using Vyapar.Application.Caching;
using Vyapar.Application.Reports;

namespace Vyapar.Infrastructure.Reporting;

/// <summary>
/// A random generation token per tenant and shop, kept in the distributed cache. Dashboard entries embed it in their
/// key, so moving it on makes every older entry unreachable (they expire on their own). If the cache is down a new
/// token is returned each time, which simply means nothing is served from cache.
/// </summary>
public sealed class ReportCacheVersion(ICacheService cache) : IReportCacheVersion
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    public static string Key(Guid tenantId, Guid shopId) => $"reports:version:{tenantId:N}:{shopId:N}";

    public async Task<string> GetAsync(Guid tenantId, Guid shopId, CancellationToken cancellationToken)
    {
        var current = await cache.GetAsync<string>(Key(tenantId, shopId), cancellationToken);
        if (!string.IsNullOrEmpty(current)) return current;
        var fresh = Guid.NewGuid().ToString("N");
        await cache.SetAsync(Key(tenantId, shopId), fresh, Lifetime, cancellationToken);
        return fresh;
    }

    public Task BumpAsync(Guid tenantId, Guid shopId, CancellationToken cancellationToken) =>
        cache.SetAsync(Key(tenantId, shopId), Guid.NewGuid().ToString("N"), Lifetime, cancellationToken);
}
