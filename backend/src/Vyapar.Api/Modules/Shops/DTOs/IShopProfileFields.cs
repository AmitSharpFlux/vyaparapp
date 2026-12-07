namespace Vyapar.Api.Modules.Shops.DTOs;

/// <summary>Profile fields shared by shop registration and profile updates.</summary>
public interface IShopProfileFields
{
    string ShopName { get; }
    string? LegalBusinessName { get; }
    string BusinessType { get; }
    string OwnerName { get; }
    string MobileNumber { get; }
    string Email { get; }
    string Address { get; }
    string City { get; }
    string State { get; }
    string Country { get; }
    string PinCode { get; }
    string? Gstin { get; }
    string? PanNumber { get; }
    string? Description { get; }
}
