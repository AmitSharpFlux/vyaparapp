using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using Vyapar.Infrastructure.Configuration;

namespace Vyapar.Infrastructure.HealthChecks;

public sealed class RedisConnectionHealthCheck(IOptions<RedisOptions> options) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var configuration = ConfigurationOptions.Parse(options.Value.Configuration);
            configuration.AbortOnConnectFail = false;
            configuration.ConnectTimeout = 1500;
            configuration.SyncTimeout = 1500;

            await using var connection = await ConnectionMultiplexer.ConnectAsync(configuration);
            await connection.GetDatabase().PingAsync();
            return HealthCheckResult.Healthy("Redis connection is available");
        }
        catch (Exception exception)
        {
            return HealthCheckResult.Degraded("Redis is unavailable; uncached operation remains available", exception);
        }
    }
}
