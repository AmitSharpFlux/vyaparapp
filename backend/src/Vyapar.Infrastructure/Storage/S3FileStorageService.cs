using System.Net;
using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Options;
using Vyapar.Application.Storage;
using Vyapar.Infrastructure.Configuration;

namespace Vyapar.Infrastructure.Storage;

/// <summary>Stores files in an S3-compatible bucket. Objects are written private; nothing is made public on the bucket.</summary>
public sealed class S3FileStorageService : IFileStorageService, IDisposable
{
    private readonly IAmazonS3 client;
    private readonly S3StorageOptions settings;
    private readonly string publicBaseUrl;

    public S3FileStorageService(IOptions<FileStorageOptions> options)
        : this(options, CreateClient(options.Value.S3))
    {
    }

    public S3FileStorageService(IOptions<FileStorageOptions> options, IAmazonS3 client)
    {
        ArgumentNullException.ThrowIfNull(options);
        settings = options.Value.S3;
        publicBaseUrl = options.Value.PublicBaseUrl.TrimEnd('/');
        this.client = client;
    }

    public async Task SaveAsync(string storageKey, Stream content, string contentType, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        StorageKey.Validate(storageKey);
        await client.PutObjectAsync(new PutObjectRequest
        {
            BucketName = settings.BucketName,
            Key = ObjectKey(storageKey),
            InputStream = content,
            ContentType = contentType,
            AutoCloseStream = false,
            ServerSideEncryptionMethod = string.IsNullOrEmpty(settings.ServiceUrl) ? ServerSideEncryptionMethod.AES256 : null,
        }, cancellationToken);
    }

    public async Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
    {
        StorageKey.Validate(storageKey);
        try
        {
            await client.DeleteObjectAsync(settings.BucketName, ObjectKey(storageKey), cancellationToken);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            // Already gone.
        }
    }

    public async Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken)
    {
        StorageKey.Validate(storageKey);
        try
        {
            using var response = await client.GetObjectAsync(settings.BucketName, ObjectKey(storageKey), cancellationToken);
            // Buffer so the caller owns a seekable stream that does not hold the HTTP connection open.
            var buffer = new MemoryStream();
            await response.ResponseStream.CopyToAsync(buffer, cancellationToken);
            buffer.Position = 0;
            return buffer;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public string GetPublicUrl(string storageKey)
    {
        StorageKey.Validate(storageKey);
        if (storageKey.StartsWith(IFileStorageService.PrivatePrefix, StringComparison.Ordinal))
            throw new ArgumentException("Private files have no public URL.", nameof(storageKey));
        return $"{publicBaseUrl}/{storageKey}";
    }

    public void Dispose() => client.Dispose();

    private string ObjectKey(string storageKey) => settings.KeyPrefix + storageKey;

    private static AmazonS3Client CreateClient(S3StorageOptions s3)
    {
        var config = new AmazonS3Config { ForcePathStyle = s3.ForcePathStyle };
        if (string.IsNullOrWhiteSpace(s3.ServiceUrl))
        {
            config.RegionEndpoint = RegionEndpoint.GetBySystemName(s3.Region);
        }
        else
        {
            config.ServiceURL = s3.ServiceUrl;
            config.AuthenticationRegion = s3.Region;
        }

        return string.IsNullOrEmpty(s3.AccessKey)
            ? new AmazonS3Client(config)
            : new AmazonS3Client(new BasicAWSCredentials(s3.AccessKey, s3.SecretKey), config);
    }
}
