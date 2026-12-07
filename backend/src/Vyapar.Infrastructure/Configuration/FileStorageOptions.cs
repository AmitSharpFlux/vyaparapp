namespace Vyapar.Infrastructure.Configuration;

public sealed class FileStorageOptions
{
    public const string SectionName = "FileStorage";

    /// <summary><c>Local</c> today. An <c>S3</c> provider can be added behind the same interface.</summary>
    public string Provider { get; set; } = "Local";

    /// <summary>Root folder for local storage. Relative paths resolve against the application content root.</summary>
    public string LocalRootPath { get; set; } = "storage";

    /// <summary>Base URL that serves stored files, e.g. <c>/media</c> or a CDN/S3 URL.</summary>
    public string PublicBaseUrl { get; set; } = "/media";
}
