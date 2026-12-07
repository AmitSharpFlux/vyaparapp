using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Shops.DTOs;

/// <summary>Registers a shop. The logo is uploaded separately (multipart) once the shop exists.</summary>
public sealed class CreateShopRequest : IShopProfileFields
{
    [Required, MaxLength(200)] public string ShopName { get; init; } = string.Empty;
    [MaxLength(200)] public string? LegalBusinessName { get; init; }
    [Required, MaxLength(50)] public string BusinessType { get; init; } = string.Empty;
    [Required, MaxLength(200)] public string OwnerName { get; init; } = string.Empty;
    [Required, MaxLength(20)] public string MobileNumber { get; init; } = string.Empty;
    [Required, EmailAddress, MaxLength(200)] public string Email { get; init; } = string.Empty;
    [Required, MaxLength(500)] public string Address { get; init; } = string.Empty;
    [Required, MaxLength(100)] public string City { get; init; } = string.Empty;
    [Required, MaxLength(100)] public string State { get; init; } = string.Empty;
    [Required, MaxLength(100)] public string Country { get; init; } = string.Empty;
    [Required, MaxLength(10)] public string PinCode { get; init; } = string.Empty;
    [MaxLength(15)] public string? Gstin { get; init; }
    [MaxLength(10)] public string? PanNumber { get; init; }
    [MaxLength(1000)] public string? Description { get; init; }
}
