using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Customers.DTOs;

/// <summary>Values to check against existing customers before saving. All fields are optional.</summary>
public sealed class DuplicateCheckRequest
{
    [MaxLength(200)] public string? CustomerName { get; init; }
    [MaxLength(20)] public string? MobileNumber { get; init; }
    [MaxLength(20)] public string? AlternateMobileNumber { get; init; }
    [MaxLength(20)] public string? WhatsAppNumber { get; init; }
    [MaxLength(15)] public string? Gstin { get; init; }
    [MaxLength(200)] public string? Email { get; init; }
    [MaxLength(10)] public string? PinCode { get; init; }

    /// <summary>The customer being edited, so it is not reported as its own duplicate.</summary>
    public Guid? ExcludeCustomerId { get; init; }
}
