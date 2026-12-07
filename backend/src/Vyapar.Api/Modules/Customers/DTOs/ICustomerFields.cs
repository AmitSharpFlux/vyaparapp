namespace Vyapar.Api.Modules.Customers.DTOs;

/// <summary>Customer profile fields shared by create and update.</summary>
public interface ICustomerFields
{
    string CustomerName { get; }
    string MobileNumber { get; }
    string? AlternateMobileNumber { get; }
    string? WhatsAppNumber { get; }
    string? Email { get; }
    Guid CustomerTypeId { get; }
    string? CompanyName { get; }
    string? Gstin { get; }
    string? PanNumber { get; }
    string BillingAddressLine1 { get; }
    string? BillingAddressLine2 { get; }
    string City { get; }
    string State { get; }
    string Country { get; }
    string PinCode { get; }
    string? Notes { get; }
}
