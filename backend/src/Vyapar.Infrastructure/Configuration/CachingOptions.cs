using Vyapar.Application.Caching;

namespace Vyapar.Infrastructure.Configuration;

/// <summary>Cache behaviour, bound from the <c>Caching</c> section (environment: <c>Caching__Minutes__Pricing=5</c>).</summary>
public sealed class CachingOptions
{
    public const string SectionName = "Caching";

    /// <summary>Turns the data caches off (the dashboard cache included); everything is then read from PostgreSQL.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>After a Redis error, Redis is skipped for this long so requests do not each wait for a timeout.</summary>
    public int RedisRetryAfterSeconds { get; set; } = 30;

    /// <summary>Lifetime of a region version token. Long, because a lost token only means a cold cache.</summary>
    public int VersionLifetimeHours { get; set; } = 168;

    /// <summary>Entry lifetime per region, in minutes (the shortest applies when an entry uses several regions).</summary>
    public Dictionary<string, int> Minutes { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        [nameof(CacheRegion.Catalogue)] = 30,
        [nameof(CacheRegion.Pricing)] = 10,
        [nameof(CacheRegion.Settings)] = 30,
        [nameof(CacheRegion.MasterData)] = 60,
        ["Dashboard"] = 5,
    };

    public TimeSpan LifetimeOf(string name, int fallbackMinutes = 10) =>
        TimeSpan.FromMinutes(Minutes.TryGetValue(name, out var minutes) && minutes > 0 ? minutes : fallbackMinutes);
}
