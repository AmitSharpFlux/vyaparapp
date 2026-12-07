using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Vyapar.Application.Caching;

namespace Vyapar.Infrastructure.Caching;

public sealed partial class RedisCacheService(
    IDistributedCache distributedCache,
    ILogger<RedisCacheService> logger) : ICacheService
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public async Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        try
        {
            var value = await distributedCache.GetStringAsync(key, cancellationToken);
            return value is null ? default : JsonSerializer.Deserialize<T>(value, SerializerOptions);
        }
        catch (Exception exception)
        {
            CacheOperationFailed(logger, exception, "read", key);
            return default;
        }
    }

    public async Task SetAsync<T>(
        string key,
        T value,
        TimeSpan expiration,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var serializedValue = JsonSerializer.Serialize(value, SerializerOptions);
            var options = new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = expiration
            };

            await distributedCache.SetStringAsync(key, serializedValue, options, cancellationToken);
        }
        catch (Exception exception)
        {
            CacheOperationFailed(logger, exception, "write", key);
        }
    }

    public async Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        try
        {
            await distributedCache.RemoveAsync(key, cancellationToken);
        }
        catch (Exception exception)
        {
            CacheOperationFailed(logger, exception, "remove", key);
        }
    }

    [LoggerMessage(
        EventId = 1001,
        Level = LogLevel.Warning,
        Message = "Redis {CacheOperation} failed for cache key {CacheKey}; continuing without cache")]
    private static partial void CacheOperationFailed(
        ILogger logger,
        Exception exception,
        string cacheOperation,
        string cacheKey);
}
