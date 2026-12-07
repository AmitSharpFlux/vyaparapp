namespace Vyapar.Application.Storage;

/// <summary>
/// Stores binary files outside the database. Callers persist only the returned storage key.
/// Implementations: local disk for development; S3 (or compatible) in deployed environments.
/// </summary>
public interface IFileStorageService
{
    /// <summary>Saves <paramref name="content"/> under <paramref name="storageKey"/> (forward-slash separated, lowercase).</summary>
    Task SaveAsync(string storageKey, Stream content, string contentType, CancellationToken cancellationToken);

    /// <summary>Deletes the file if it exists. Never throws for a missing file.</summary>
    Task DeleteAsync(string storageKey, CancellationToken cancellationToken);

    /// <summary>Returns a URL a browser can use to fetch the file.</summary>
    string GetPublicUrl(string storageKey);
}
