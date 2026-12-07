using Vyapar.Api.Modules.Customers.DTOs;
using Vyapar.Application.Customers;
using Vyapar.Domain.Entities.Customers;

namespace Vyapar.Api.Modules.Customers;

/// <summary>Normalized values to compare against existing customers.</summary>
public sealed record DuplicateProbe(
    string? NormalizedName,
    string? MobileNumber,
    string? AlternateMobileNumber,
    string? WhatsAppNumber,
    string? Gstin,
    string? Email,
    string? PinCode,
    Guid? ExcludeCustomerId = null)
{
    public IEnumerable<string> PhoneNumbers => new[] { MobileNumber, AlternateMobileNumber, WhatsAppNumber }.OfType<string>();

    public static DuplicateProbe From(CustomerProfile profile, Guid? excludeCustomerId = null) => new(
        profile.NormalizedName, profile.MobileNumber, profile.AlternateMobileNumber, profile.WhatsAppNumber,
        profile.Gstin, profile.Email, profile.PinCode, excludeCustomerId);
}

/// <summary>
/// Finds possible duplicates across the whole business (all shops). Never merges. A shared phone number
/// (mobile, alternate or WhatsApp, compared in E.164) or GSTIN is a match; a shared name is a match only with
/// a shared PIN code or email, because common names alone are not evidence of a duplicate.
/// </summary>
public sealed class CustomerDuplicateDetector(ICustomerRepository customers)
{
    public const string ReasonMobile = "mobile_number";
    public const string ReasonWhatsApp = "whatsapp_number";
    public const string ReasonGstin = "gstin";
    public const string ReasonNameAndContact = "name_and_contact";

    public async Task<IReadOnlyList<PossibleDuplicateResponse>> FindAsync(DuplicateProbe probe, CancellationToken cancellationToken)
    {
        var candidates = await LoadCandidatesAsync([probe], cancellationToken);
        return Match(probe, candidates);
    }

    public Task<List<Customer>> LoadCandidatesAsync(IReadOnlyCollection<DuplicateProbe> probes, CancellationToken cancellationToken)
    {
        var phones = probes.SelectMany(p => p.PhoneNumbers).Distinct(StringComparer.Ordinal).ToList();
        var gstins = probes.Select(p => p.Gstin).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        var names = probes.Select(p => p.NormalizedName).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        if (phones.Count == 0 && gstins.Count == 0 && names.Count == 0)
        {
            return Task.FromResult(new List<Customer>());
        }

        var exclude = probes.Count == 1 ? probes.First().ExcludeCustomerId : null;
        return customers.FindDuplicateCandidatesAsync(new DuplicateCandidateQuery(phones, gstins, names, exclude), cancellationToken);
    }

    public static IReadOnlyList<PossibleDuplicateResponse> Match(DuplicateProbe probe, IEnumerable<Customer> candidates)
    {
        ArgumentNullException.ThrowIfNull(probe);
        var callingNumbers = new[] { probe.MobileNumber, probe.AlternateMobileNumber }.OfType<string>().ToHashSet(StringComparer.Ordinal);
        var results = new List<PossibleDuplicateResponse>();
        foreach (var candidate in candidates)
        {
            if (candidate.CustomerId == probe.ExcludeCustomerId)
            {
                continue;
            }

            var candidatePhones = new[] { candidate.MobileNumber, candidate.AlternateMobileNumber, candidate.WhatsAppNumber }.OfType<string>().ToHashSet(StringComparer.Ordinal);
            var reasons = new List<string>();
            if (callingNumbers.Overlaps(candidatePhones))
            {
                reasons.Add(ReasonMobile);
            }

            if (probe.WhatsAppNumber is not null && candidatePhones.Contains(probe.WhatsAppNumber) && !callingNumbers.Contains(probe.WhatsAppNumber))
            {
                reasons.Add(ReasonWhatsApp);
            }

            if (probe.Gstin is not null && probe.Gstin == candidate.Gstin)
            {
                reasons.Add(ReasonGstin);
            }

            if (probe.NormalizedName is not null && probe.NormalizedName == candidate.NormalizedName
                && ((probe.PinCode is not null && probe.PinCode == candidate.PinCode)
                    || (probe.Email is not null && string.Equals(probe.Email, candidate.Email, StringComparison.OrdinalIgnoreCase))))
            {
                reasons.Add(ReasonNameAndContact);
            }

            if (reasons.Count > 0)
            {
                results.Add(new PossibleDuplicateResponse(candidate.CustomerId, candidate.CustomerCode, candidate.CustomerName, candidate.MobileNumber, candidate.Gstin, candidate.City, candidate.IsActive, reasons));
            }
        }

        return results;
    }
}
