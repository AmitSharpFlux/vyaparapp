using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Customers.DTOs;

public sealed class CreateCustomerRequest : ICustomerFields
{
    [Required, MaxLength(200)] public string CustomerName { get; init; } = string.Empty;
    [Required, MaxLength(20)] public string MobileNumber { get; init; } = string.Empty;
    [MaxLength(20)] public string? AlternateMobileNumber { get; init; }
    [MaxLength(20)] public string? WhatsAppNumber { get; init; }
    [EmailAddress, MaxLength(200)] public string? Email { get; init; }
    [Required] public Guid CustomerTypeId { get; init; }
    [MaxLength(200)] public string? CompanyName { get; init; }
    [MaxLength(15)] public string? Gstin { get; init; }
    [MaxLength(10)] public string? PanNumber { get; init; }
    [Required, MaxLength(250)] public string BillingAddressLine1 { get; init; } = string.Empty;
    [MaxLength(250)] public string? BillingAddressLine2 { get; init; }
    [Required, MaxLength(100)] public string City { get; init; } = string.Empty;
    [Required, MaxLength(100)] public string State { get; init; } = string.Empty;
    [Required, MaxLength(100)] public string Country { get; init; } = string.Empty;
    [Required, MaxLength(10)] public string PinCode { get; init; } = string.Empty;
    [MaxLength(2000)] public string? Notes { get; init; }

    /// <summary>Set to true to save even though possible duplicates were reported (HTTP 409, code <c>possible_duplicate</c>).</summary>
    public bool ConfirmDuplicate { get; init; }

    /// <summary>Optional first delivery address; becomes the default. Omit to add delivery addresses later.</summary>
    public CustomerAddressRequest? DeliveryAddress { get; init; }
}
