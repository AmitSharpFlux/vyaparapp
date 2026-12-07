using System.Text.RegularExpressions;

namespace Vyapar.Domain.Validation;

/// <summary>
/// Normalizes phone numbers to E.164 so they can be compared. Indian numbers (10 digits starting 6–9, with an
/// optional +91, 91 or 0 prefix) become <c>+91XXXXXXXXXX</c>. Other numbers must already carry their country code.
/// </summary>
public static partial class PhoneNumberNormalizer
{
    /// <summary>Returns the E.164 form, or null when the input is not a valid number.</summary>
    /// <param name="allowInternational">When false, only Indian numbers are accepted.</param>
    public static string? Normalize(string? value, bool allowInternational = true)
    {
        var compact = SeparatorPattern().Replace(value ?? string.Empty, string.Empty);
        var indian = IndianMobilePattern().Match(compact);
        if (indian.Success)
        {
            return "+91" + indian.Groups["number"].Value;
        }

        if (compact.StartsWith("00", StringComparison.Ordinal))
        {
            compact = "+" + compact[2..];
        }

        return allowInternational && InternationalPattern().IsMatch(compact) ? compact : null;
    }

    /// <summary>Digits only, used for "contains" searches.</summary>
    public static string Digits(string? value) => NonDigitPattern().Replace(value ?? string.Empty, string.Empty);

    [GeneratedRegex(@"[\s\-().]", RegexOptions.CultureInvariant)]
    private static partial Regex SeparatorPattern();

    [GeneratedRegex(@"^(?:\+91|91|0)?(?<number>[6-9][0-9]{9})$", RegexOptions.CultureInvariant)]
    private static partial Regex IndianMobilePattern();

    [GeneratedRegex(@"^\+[1-9][0-9]{7,14}$", RegexOptions.CultureInvariant)]
    private static partial Regex InternationalPattern();

    [GeneratedRegex("[^0-9]", RegexOptions.CultureInvariant)]
    private static partial Regex NonDigitPattern();
}
