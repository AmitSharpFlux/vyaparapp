using System.Text.RegularExpressions;

namespace Vyapar.Infrastructure.Storage;

/// <summary>Storage key rules shared by every provider: lowercase, forward slashes, no traversal.</summary>
public static partial class StorageKey
{
    public static void Validate(string storageKey)
    {
        if (string.IsNullOrWhiteSpace(storageKey) || !Pattern().IsMatch(storageKey) || storageKey.Contains("..", StringComparison.Ordinal) || storageKey.Contains("//", StringComparison.Ordinal))
        {
            throw new ArgumentException("Invalid storage key.", nameof(storageKey));
        }
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9/_.-]{0,499}$", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
