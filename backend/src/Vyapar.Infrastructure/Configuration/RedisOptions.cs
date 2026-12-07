namespace Vyapar.Infrastructure.Configuration;

public sealed class RedisOptions
{
    public const string SectionName = "Redis";

    public string Configuration { get; set; } = "localhost:6379";

    public string InstanceName { get; set; } = "vyapar:";
}
