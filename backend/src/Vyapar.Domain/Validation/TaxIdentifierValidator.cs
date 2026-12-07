using System.Text.RegularExpressions;

namespace Vyapar.Domain.Validation;

/// <summary>Format validation for Indian tax identifiers (GSTIN and PAN).</summary>
public static partial class TaxIdentifierValidator
{
    private const string GstinCharacters = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";

    public static bool IsValidPan(string? pan) => pan is not null && PanPattern().IsMatch(pan);

    /// <summary>Validates GSTIN structure (state code, embedded PAN, entity code, 'Z') and its check character.</summary>
    public static bool IsValidGstin(string? gstin)
    {
        if (gstin is null || !GstinPattern().IsMatch(gstin))
        {
            return false;
        }

        var stateCode = int.Parse(gstin.AsSpan(0, 2), System.Globalization.CultureInfo.InvariantCulture);
        if (stateCode is < 1 or > 38 && stateCode is not 97 and not 99)
        {
            return false;
        }

        return ComputeGstinCheckCharacter(gstin.AsSpan(0, 14)) == gstin[14];
    }

    /// <summary>Returns the PAN embedded in characters 3–12 of a GSTIN.</summary>
    public static string EmbeddedPan(string gstin) => gstin.Substring(2, 10);

    /// <summary>GSTIN check character: Luhn mod-36 over the first 14 characters.</summary>
    public static char ComputeGstinCheckCharacter(ReadOnlySpan<char> first14)
    {
        var sum = 0;
        for (var i = 0; i < first14.Length; i++)
        {
            var value = GstinCharacters.IndexOf(first14[i], StringComparison.Ordinal);
            var product = value * (i % 2 == 0 ? 1 : 2);
            sum += (product / 36) + (product % 36);
        }

        return GstinCharacters[(36 - (sum % 36)) % 36];
    }

    [GeneratedRegex("^[A-Z]{5}[0-9]{4}[A-Z]$", RegexOptions.CultureInvariant)]
    private static partial Regex PanPattern();

    [GeneratedRegex("^[0-9]{2}[A-Z]{5}[0-9]{4}[A-Z][1-9A-Z]Z[0-9A-Z]$", RegexOptions.CultureInvariant)]
    private static partial Regex GstinPattern();
}
