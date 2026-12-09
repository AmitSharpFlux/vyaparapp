namespace Vyapar.Infrastructure.Configuration;

public sealed class RedisOptions
{
    public const string SectionName = "Redis";

    public string Configuration { get; set; } = "localhost:6379";

    public string InstanceName { get; set; } = "vyapar:";

    /// <summary>
    /// Prefix of publish/subscribe channels. The API and the worker have different instance names (their caches are
    /// separate), so the channels they share use this prefix instead.
    /// </summary>
    public string ChannelPrefix { get; set; } = "vyapar:";
}
