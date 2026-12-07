using System.Text.RegularExpressions;

namespace Vyapar.Domain.Validation;

/// <summary>Country-aware postal code rules shared by shop and customer addresses.</summary>
public static partial class AddressRules
{
    public static bool IsIndia(string? country) =>
        country is not null && (country.Trim().Equals("India", StringComparison.OrdinalIgnoreCase) || country.Trim().Equals("IN", StringComparison.OrdinalIgnoreCase));

    /// <summary>India: 6 digits not starting with 0. Elsewhere: 3–10 letters, digits, spaces or hyphens.</summary>
    public static bool IsValidPostalCode(string? postalCode, string? country) =>
        postalCode is not null && (IsIndia(country) ? IndianPinPattern() : PostalCodePattern()).IsMatch(postalCode.Trim().ToUpperInvariant());

    [GeneratedRegex("^[1-9][0-9]{5}$", RegexOptions.CultureInvariant)]
    private static partial Regex IndianPinPattern();

    [GeneratedRegex("^[A-Z0-9][A-Z0-9 -]{1,8}[A-Z0-9]$", RegexOptions.CultureInvariant)]
    private static partial Regex PostalCodePattern();
}
