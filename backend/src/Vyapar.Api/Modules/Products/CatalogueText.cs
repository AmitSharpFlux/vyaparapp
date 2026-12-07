using System.Text.RegularExpressions;

namespace Vyapar.Api.Modules.Products;

/// <summary>Normalization shared by categories, products and attributes.</summary>
public static partial class CatalogueText
{
    public static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : Whitespace().Replace(value.Trim(), " ");

    /// <summary>Lower-case with single spaces: the form used for search and name uniqueness.</summary>
    public static string NormalizeName(string value) => Whitespace().Replace(value.Trim(), " ").ToLowerInvariant();

    /// <summary>Upper-case code derived from a name ("Basmati Rice" → BASMATI-RICE), or <paramref name="fallback"/>.</summary>
    public static string CodeFromName(string name, string fallback, int maxLength = 30)
    {
        var slug = NonCodeCharacters().Replace(name.ToUpperInvariant(), "-").Trim('-');
        if (slug.Length > maxLength)
        {
            slug = slug[..maxLength].TrimEnd('-');
        }

        return slug.Length == 0 ? fallback : slug;
    }

    /// <summary>First candidate not in use: CODE, CODE-2, CODE-3…</summary>
    public static string Unique(string baseCode, Func<string, bool> isTaken)
    {
        ArgumentNullException.ThrowIfNull(isTaken);
        var candidate = baseCode;
        for (var n = 2; isTaken(candidate); n++)
        {
            candidate = $"{baseCode}-{n}";
        }

        return candidate;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex("[^A-Z0-9]+")]
    private static partial Regex NonCodeCharacters();
}
