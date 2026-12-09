namespace Vyapar.Infrastructure.Configuration;

public sealed class FileStorageOptions
{
    public const string SectionName = "FileStorage";

    /// <summary><c>Local</c> (disk; development or a single server with a persistent volume) or <c>S3</c> (any S3-compatible store).</summary>
    public string Provider { get; set; } = "Local";

    /// <summary>Root folder for local storage. Relative paths resolve against the application content root.</summary>
    public string LocalRootPath { get; set; } = "storage";

    /// <summary>Base URL that serves stored files, e.g. <c>/media</c> or a CDN URL.</summary>
    public string PublicBaseUrl { get; set; } = "/media";

    public S3StorageOptions S3 { get; set; } = new();

    public bool IsS3 => string.Equals(Provider, "S3", StringComparison.OrdinalIgnoreCase);

    public bool IsValid => string.Equals(Provider, "Local", StringComparison.OrdinalIgnoreCase) || (IsS3 && S3.IsComplete);
}

/// <summary>
/// S3-compatible storage (AWS S3, MinIO, Cloudflare R2, DigitalOcean Spaces, Wasabi...). The bucket stays private:
/// public files (logos, product images) are streamed by the API under <see cref="FileStorageOptions.PublicBaseUrl"/>
/// (or by a CDN placed in front of the bucket); private files (invoices, exports) only through authorized endpoints.
/// </summary>
public sealed class S3StorageOptions
{
    public string BucketName { get; set; } = string.Empty;

    /// <summary>AWS region, e.g. <c>ap-south-1</c>. Also used to sign requests to other providers.</summary>
    public string Region { get; set; } = "ap-south-1";

    /// <summary>Endpoint for non-AWS providers, e.g. <c>http://minio:9000</c>. Empty for AWS.</summary>
    public string? ServiceUrl { get; set; }

    /// <summary>Path-style addressing (required by MinIO and most self-hosted stores).</summary>
    public bool ForcePathStyle { get; set; }

    /// <summary>Access key. Leave both keys empty to use the default AWS credential chain (instance role, environment).</summary>
    public string? AccessKey { get; set; }

    public string? SecretKey { get; set; }

    /// <summary>Optional key prefix, e.g. <c>production/</c>, to share a bucket between environments.</summary>
    public string KeyPrefix { get; set; } = string.Empty;

    public bool IsComplete => !string.IsNullOrWhiteSpace(BucketName) && (string.IsNullOrEmpty(AccessKey) == string.IsNullOrEmpty(SecretKey));
}
