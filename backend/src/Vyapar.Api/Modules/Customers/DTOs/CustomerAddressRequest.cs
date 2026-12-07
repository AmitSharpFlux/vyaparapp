using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Customers.DTOs;

/// <summary>A structured delivery address.</summary>
public sealed class CustomerAddressRequest
{
    [MaxLength(50)] public string? Label { get; init; }
    [MaxLength(200)] public string? ContactName { get; init; }
    [MaxLength(20)] public string? ContactPhone { get; init; }
    [Required, MaxLength(250)] public string AddressLine1 { get; init; } = string.Empty;
    [MaxLength(250)] public string? AddressLine2 { get; init; }
    [MaxLength(150)] public string? Landmark { get; init; }
    [Required, MaxLength(100)] public string City { get; init; } = string.Empty;
    [Required, MaxLength(100)] public string State { get; init; } = string.Empty;
    [Required, MaxLength(100)] public string Country { get; init; } = string.Empty;
    [Required, MaxLength(10)] public string PinCode { get; init; } = string.Empty;

    /// <summary>Make this the default delivery address. The first address is always the default.</summary>
    public bool IsDefault { get; init; }
}
