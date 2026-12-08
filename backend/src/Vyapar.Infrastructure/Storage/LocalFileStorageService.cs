using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Vyapar.Application.Storage;
using Vyapar.Infrastructure.Configuration;

namespace Vyapar.Infrastructure.Storage;

/// <summary>Development storage on the local disk. Keys are validated so they cannot escape the root folder.</summary>
public sealed partial class LocalFileStorageService(IOptions<FileStorageOptions> options) : IFileStorageService
{
    private readonly string rootPath = Path.GetFullPath(options.Value.LocalRootPath);
    private readonly string publicBaseUrl = options.Value.PublicBaseUrl.TrimEnd('/');

    public string RootPath => rootPath;

    public async Task SaveAsync(string storageKey, Stream content, string contentType, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var path = Resolve(storageKey);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await content.CopyToAsync(file, cancellationToken);
    }

    public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
    {
        var path = Resolve(storageKey);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken)
    {
        var path = Resolve(storageKey);
        Stream? stream = File.Exists(path)
            ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true)
            : null;
        return Task.FromResult(stream);
    }

    public string GetPublicUrl(string storageKey)
    {
        Resolve(storageKey);
        if (storageKey.StartsWith(IFileStorageService.PrivatePrefix, StringComparison.Ordinal))
            throw new ArgumentException("Private files have no public URL.", nameof(storageKey));
        return $"{publicBaseUrl}/{storageKey}";
    }

    private string Resolve(string storageKey)
    {
        if (string.IsNullOrWhiteSpace(storageKey) || !KeyPattern().IsMatch(storageKey) || storageKey.Contains("..", StringComparison.Ordinal))
        {
            throw new ArgumentException("Invalid storage key.", nameof(storageKey));
        }

        var path = Path.GetFullPath(Path.Combine(rootPath, storageKey));
        if (!path.StartsWith(rootPath + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new ArgumentException("Storage key escapes the storage root.", nameof(storageKey));
        }

        return path;
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9/_.-]{0,499}$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();
}
