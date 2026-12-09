using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Vyapar.Application.Caching;
using Vyapar.Infrastructure.Configuration;

namespace Vyapar.Infrastructure.Caching;

/// <summary>
/// Shared circuit breaker for Redis. After a failure Redis is skipped for <see cref="CachingOptions.RedisRetryAfterSeconds"/>,
/// so an outage costs one timeout per period instead of one per request; the application keeps working from PostgreSQL.
/// </summary>
public sealed class CacheAvailability(IOptions<CachingOptions> options, TimeProvider clock)
{
    private long reopenAtTicks;

    public bool IsAvailable => clock.GetUtcNow().UtcTicks >= Interlocked.Read(ref reopenAtTicks);

    /// <summary>Returns true when this call opened the breaker (so the caller logs the outage once).</summary>
    public bool ReportFailure()
    {
        var wasAvailable = IsAvailable;
        Interlocked.Exchange(ref reopenAtTicks, clock.GetUtcNow().AddSeconds(Math.Max(1, options.Value.RedisRetryAfterSeconds)).UtcTicks);
        return wasAvailable;
    }
}

public sealed partial class RedisCacheService(
    IDistributedCache distributedCache,
    CacheAvailability availability,
    ILogger<RedisCacheService> logger) : ICacheService
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public async Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        if (!availability.IsAvailable) return default;
        try
        {
            var value = await distributedCache.GetStringAsync(key, cancellationToken);
            return value is null ? default : JsonSerializer.Deserialize<T>(value, SerializerOptions);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Failed(exception, "read", key);
            return default;
        }
    }

    public async Task SetAsync<T>(
        string key,
        T value,
        TimeSpan expiration,
        CancellationToken cancellationToken = default)
    {
        if (!availability.IsAvailable) return;
        try
        {
            var serializedValue = JsonSerializer.Serialize(value, SerializerOptions);
            var options = new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = expiration
            };

            await distributedCache.SetStringAsync(key, serializedValue, options, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Failed(exception, "write", key);
        }
    }

    public async Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        if (!availability.IsAvailable) return;
        try
        {
            await distributedCache.RemoveAsync(key, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Failed(exception, "remove", key);
        }
    }

    private void Failed(Exception exception, string operation, string key)
    {
        if (availability.ReportFailure()) CacheOperationFailed(logger, exception, operation, key);
    }

    [LoggerMessage(
        EventId = 1001,
        Level = LogLevel.Warning,
        Message = "Redis {CacheOperation} failed for cache key {CacheKey}; continuing without cache until Redis answers again")]
    private static partial void CacheOperationFailed(
        ILogger logger,
        Exception exception,
        string cacheOperation,
        string cacheKey);
}
