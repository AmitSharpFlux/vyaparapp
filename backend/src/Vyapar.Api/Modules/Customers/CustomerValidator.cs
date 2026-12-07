using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using Vyapar.Api.Modules.Customers.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Domain.Validation;

namespace Vyapar.Api.Modules.Customers;

/// <summary>Normalized, validated customer profile values.</summary>
public sealed record CustomerProfile(
    string CustomerName,
    string NormalizedName,
    string MobileNumber,
    string? AlternateMobileNumber,
    string? WhatsAppNumber,
    string? Email,
    Guid CustomerTypeId,
    string? CompanyName,
    string? Gstin,
    string? PanNumber,
    string BillingAddressLine1,
    string? BillingAddressLine2,
    string City,
    string State,
    string Country,
    string PinCode,
    string? Notes);

public sealed record AddressValues(
    string? Label,
    string? ContactName,
    string? ContactPhone,
    string AddressLine1,
    string? AddressLine2,
    string? Landmark,
    string City,
    string State,
    string Country,
    string PinCode);

/// <summary>
/// Customer validation and normalization, shared by the API and the importer: phone numbers to E.164,
/// GSTIN/PAN upper case with structure, check-character and consistency checks, country-aware PIN codes.
/// </summary>
public static partial class CustomerValidator
{
    private static readonly EmailAddressAttribute EmailRule = new();

    public static CustomerProfile Validate(ICustomerFields request, IReadOnlySet<Guid> validTypeIds)
    {
        var errors = new Dictionary<string, string[]>();
        var profile = Validate(request, validTypeIds, errors, string.Empty);
        return errors.Count > 0 ? throw new RequestValidationException(errors) : profile!;
    }

    /// <summary>Collects errors (keyed <paramref name="prefix"/> + field name) instead of throwing. Returns null when invalid.</summary>
    public static CustomerProfile? Validate(ICustomerFields request, IReadOnlySet<Guid> validTypeIds, Dictionary<string, string[]> errors, string prefix)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(validTypeIds);
        ArgumentNullException.ThrowIfNull(errors);
        var before = errors.Count;
        void Error(string field, string message) => errors.TryAdd(prefix + field, [message]);

        var name = Clean(request.CustomerName);
        Require(name, nameof(request.CustomerName), 200, Error);

        var mobile = PhoneNumberNormalizer.Normalize(request.MobileNumber);
        if (mobile is null)
        {
            Error(nameof(request.MobileNumber), Clean(request.MobileNumber) is null ? "Mobile number is required." : InvalidPhone);
        }

        var alternate = OptionalPhone(request.AlternateMobileNumber, nameof(request.AlternateMobileNumber), Error);
        var whatsApp = OptionalPhone(request.WhatsAppNumber, nameof(request.WhatsAppNumber), Error);

        var email = Clean(request.Email)?.ToLowerInvariant();
        if (email is not null && (email.Length > 200 || !EmailRule.IsValid(email)))
        {
            Error(nameof(request.Email), "Enter a valid email address.");
        }

        if (!validTypeIds.Contains(request.CustomerTypeId))
        {
            Error(nameof(request.CustomerTypeId), "Select a valid customer type.");
        }

        var company = Clean(request.CompanyName);
        MaxLength(company, nameof(request.CompanyName), 200, Error);

        var gstin = Clean(request.Gstin)?.ToUpperInvariant();
        if (gstin is not null && !TaxIdentifierValidator.IsValidGstin(gstin))
        {
            Error(nameof(request.Gstin), "Enter a valid 15-character GSTIN.");
            gstin = null;
        }

        var pan = Clean(request.PanNumber)?.ToUpperInvariant();
        if (pan is not null && !TaxIdentifierValidator.IsValidPan(pan))
        {
            Error(nameof(request.PanNumber), "Enter a valid 10-character PAN (e.g. ABCDE1234F).");
            pan = null;
        }

        if (gstin is not null && pan is not null && TaxIdentifierValidator.EmbeddedPan(gstin) != pan)
        {
            Error(nameof(request.PanNumber), "PAN does not match the PAN contained in the GSTIN.");
        }

        var line1 = Clean(request.BillingAddressLine1);
        Require(line1, nameof(request.BillingAddressLine1), 250, Error);
        var line2 = Clean(request.BillingAddressLine2);
        MaxLength(line2, nameof(request.BillingAddressLine2), 250, Error);
        var city = Clean(request.City);
        Require(city, nameof(request.City), 100, Error);
        var state = Clean(request.State);
        Require(state, nameof(request.State), 100, Error);
        var country = Clean(request.Country);
        Require(country, nameof(request.Country), 100, Error);
        var pin = Clean(request.PinCode)?.ToUpperInvariant();
        if (!AddressRules.IsValidPostalCode(pin, country))
        {
            Error(nameof(request.PinCode), AddressRules.IsIndia(country) ? "Enter a valid 6-digit PIN code." : "Enter a valid postal code.");
        }

        var notes = Clean(request.Notes);
        MaxLength(notes, nameof(request.Notes), 2000, Error);

        if (errors.Count > before)
        {
            return null;
        }

        return new CustomerProfile(name!, NormalizeName(name!), mobile!, alternate, whatsApp, email, request.CustomerTypeId, company, gstin, pan, line1!, line2, city!, state!, country!, pin!, notes);
    }

    public static AddressValues ValidateAddress(CustomerAddressRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        var address = ValidateAddress(request, errors, string.Empty);
        return errors.Count > 0 ? throw new RequestValidationException(errors) : address!;
    }

    public static AddressValues? ValidateAddress(CustomerAddressRequest request, Dictionary<string, string[]> errors, string prefix)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(errors);
        var before = errors.Count;
        void Error(string field, string message) => errors.TryAdd(prefix + field, [message]);

        var label = Clean(request.Label);
        MaxLength(label, nameof(request.Label), 50, Error);
        var contactName = Clean(request.ContactName);
        MaxLength(contactName, nameof(request.ContactName), 200, Error);
        var contactPhone = OptionalPhone(request.ContactPhone, nameof(request.ContactPhone), Error);
        var line1 = Clean(request.AddressLine1);
        Require(line1, nameof(request.AddressLine1), 250, Error);
        var line2 = Clean(request.AddressLine2);
        MaxLength(line2, nameof(request.AddressLine2), 250, Error);
        var landmark = Clean(request.Landmark);
        MaxLength(landmark, nameof(request.Landmark), 150, Error);
        var city = Clean(request.City);
        Require(city, nameof(request.City), 100, Error);
        var state = Clean(request.State);
        Require(state, nameof(request.State), 100, Error);
        var country = Clean(request.Country);
        Require(country, nameof(request.Country), 100, Error);
        var pin = Clean(request.PinCode)?.ToUpperInvariant();
        if (!AddressRules.IsValidPostalCode(pin, country))
        {
            Error(nameof(request.PinCode), AddressRules.IsIndia(country) ? "Enter a valid 6-digit PIN code." : "Enter a valid postal code.");
        }

        return errors.Count > before ? null : new AddressValues(label, contactName, contactPhone, line1!, line2, landmark, city!, state!, country!, pin!);
    }

    /// <summary>Lower case, trimmed, single spaces: used for name search and duplicate matching.</summary>
    public static string NormalizeName(string name) => WhitespacePattern().Replace(name.Trim(), " ").ToLowerInvariant();

    public static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private const string InvalidPhone = "Enter a valid 10-digit Indian mobile number, or an international number starting with +country code.";

    private static string? OptionalPhone(string? value, string field, Action<string, string> error)
    {
        if (Clean(value) is null)
        {
            return null;
        }

        var normalized = PhoneNumberNormalizer.Normalize(value);
        if (normalized is null)
        {
            error(field, InvalidPhone);
        }

        return normalized;
    }

    private static void Require(string? value, string field, int maxLength, Action<string, string> error)
    {
        if (value is null)
        {
            error(field, "This field is required.");
        }
        else
        {
            MaxLength(value, field, maxLength, error);
        }
    }

    private static void MaxLength(string? value, string field, int maxLength, Action<string, string> error)
    {
        if (value is not null && value.Length > maxLength)
        {
            error(field, $"Must be at most {maxLength} characters.");
        }
    }

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhitespacePattern();
}
