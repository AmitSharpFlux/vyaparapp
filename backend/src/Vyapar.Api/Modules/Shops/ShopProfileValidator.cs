using System.Text.RegularExpressions;
using Vyapar.Api.Modules.Shops.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Domain.Entities.Shops;
using Vyapar.Domain.Validation;

namespace Vyapar.Api.Modules.Shops;

/// <summary>Normalized, validated shop profile values ready to be written to a <see cref="Shop"/>.</summary>
public sealed record ShopProfile(
    string ShopName,
    string? LegalBusinessName,
    string BusinessType,
    string OwnerName,
    string MobileNumber,
    string Email,
    string Address,
    string City,
    string State,
    string Country,
    string PinCode,
    string? Gstin,
    string? PanNumber,
    string? Description);

/// <summary>
/// Business validation beyond data annotations: business type, Indian mobile/PIN formats,
/// GSTIN (structure + check character) and PAN, and GSTIN/PAN consistency. GSTIN and PAN stay optional.
/// </summary>
public static partial class ShopProfileValidator
{
    public static ShopProfile Validate(IShopProfileFields request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>();
        var country = Clean(request.Country) ?? string.Empty;
        var isIndia = IsIndia(country);

        var businessType = Clean(request.BusinessType) ?? string.Empty;
        if (!ShopReferenceData.IsValid(ShopReferenceData.BusinessTypes, businessType))
        {
            errors[nameof(request.BusinessType)] = ["Select a valid business type."];
        }

        var mobile = NormalizeMobile(request.MobileNumber, isIndia);
        if (mobile is null)
        {
            errors[nameof(request.MobileNumber)] = [isIndia ? "Enter a valid 10-digit Indian mobile number." : "Enter a valid mobile number in international format (+countrycode...)."];
        }

        var pin = Clean(request.PinCode)?.ToUpperInvariant() ?? string.Empty;
        if (!(isIndia ? IndianPinPattern() : PostalCodePattern()).IsMatch(pin))
        {
            errors[nameof(request.PinCode)] = [isIndia ? "Enter a valid 6-digit PIN code." : "Enter a valid postal code."];
        }

        var gstin = Clean(request.Gstin)?.ToUpperInvariant();
        if (gstin is not null && !TaxIdentifierValidator.IsValidGstin(gstin))
        {
            errors[nameof(request.Gstin)] = ["Enter a valid 15-character GSTIN."];
        }

        var pan = Clean(request.PanNumber)?.ToUpperInvariant();
        if (pan is not null && !TaxIdentifierValidator.IsValidPan(pan))
        {
            errors[nameof(request.PanNumber)] = ["Enter a valid 10-character PAN (e.g. ABCDE1234F)."];
        }

        if (gstin is not null && pan is not null && !errors.ContainsKey(nameof(request.Gstin)) && !errors.ContainsKey(nameof(request.PanNumber))
            && TaxIdentifierValidator.EmbeddedPan(gstin) != pan)
        {
            errors[nameof(request.PanNumber)] = ["PAN does not match the PAN contained in the GSTIN."];
        }

        RequireText(errors, nameof(request.ShopName), request.ShopName);
        RequireText(errors, nameof(request.OwnerName), request.OwnerName);
        RequireText(errors, nameof(request.Address), request.Address);
        RequireText(errors, nameof(request.City), request.City);
        RequireText(errors, nameof(request.State), request.State);
        RequireText(errors, nameof(request.Country), request.Country);

        if (errors.Count > 0)
        {
            throw new RequestValidationException(errors);
        }

        return new ShopProfile(
            Clean(request.ShopName)!,
            Clean(request.LegalBusinessName),
            businessType,
            Clean(request.OwnerName)!,
            mobile!,
            request.Email.Trim().ToLowerInvariant(),
            Clean(request.Address)!,
            Clean(request.City)!,
            Clean(request.State)!,
            country,
            pin,
            gstin,
            pan,
            Clean(request.Description));
    }

    /// <summary>Validates an optional GSTIN supplied outside the profile form (tax settings).</summary>
    public static string? ValidateGstin(string? value, string? shopPan, string field)
    {
        var gstin = Clean(value)?.ToUpperInvariant();
        if (gstin is null)
        {
            return null;
        }

        if (!TaxIdentifierValidator.IsValidGstin(gstin))
        {
            throw new RequestValidationException(field, "Enter a valid 15-character GSTIN.");
        }

        if (shopPan is not null && TaxIdentifierValidator.EmbeddedPan(gstin) != shopPan)
        {
            throw new RequestValidationException(field, "GSTIN does not match the PAN on the shop profile.");
        }

        return gstin;
    }

    public static bool IsIndia(string country) =>
        country.Equals("India", StringComparison.OrdinalIgnoreCase) || country.Equals("IN", StringComparison.OrdinalIgnoreCase);

    private static string? NormalizeMobile(string? value, bool isIndia) =>
        PhoneNumberNormalizer.Normalize(value, allowInternational: !isIndia);

    private static void RequireText(Dictionary<string, string[]> errors, string field, string? value)
    {
        if (Clean(value) is null)
        {
            errors.TryAdd(field, ["This field is required."]);
        }
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    [GeneratedRegex("^[1-9][0-9]{5}$", RegexOptions.CultureInvariant)]
    private static partial Regex IndianPinPattern();

    [GeneratedRegex("^[A-Z0-9][A-Z0-9 -]{1,8}[A-Z0-9]$", RegexOptions.CultureInvariant)]
    private static partial Regex PostalCodePattern();
}
