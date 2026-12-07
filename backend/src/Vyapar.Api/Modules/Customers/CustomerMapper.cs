using Vyapar.Api.Modules.Customers.DTOs;
using Vyapar.Domain.Entities.Customers;

namespace Vyapar.Api.Modules.Customers;

internal static class CustomerMapper
{
    public static CustomerTypeResponse ToResponse(this CustomerType type) =>
        new(type.CustomerTypeId, type.TypeCode, type.TypeName, type.TenantId is null);

    public static CustomerListItemResponse ToListItem(this Customer c) => new(
        c.CustomerId, c.CustomerCode, c.CustomerName, c.MobileNumber, c.WhatsAppNumber, c.CompanyName, c.Gstin, c.City,
        c.CustomerType.ToResponse(), c.IsActive, c.CreatedAt, c.UpdatedAt);

    public static CustomerResponse ToResponse(this Customer c, Guid? currentShopId, bool includeCreditNotes) => new(
        c.CustomerId, c.CustomerCode, c.CustomerName, c.MobileNumber, c.AlternateMobileNumber, c.WhatsAppNumber, c.Email,
        c.CustomerType.ToResponse(), c.CompanyName, c.Gstin, c.PanNumber, c.BillingAddressLine1, c.BillingAddressLine2,
        c.City, c.State, c.Country, c.PinCode, c.Notes, c.IsActive,
        c.ShopMappings.Any(m => m.ShopId == currentShopId), c.ShopMappings.Count,
        c.Addresses.OrderByDescending(a => a.IsDefault).ThenBy(a => a.CreatedAt).Select(ToResponse).ToList(),
        c.CreditSetting.ToResponse(includeCreditNotes),
        c.CreatedAt, c.UpdatedAt);

    public static CustomerAddressResponse ToResponse(this CustomerAddress a) => new(
        a.CustomerAddressId, a.Label, a.ContactName, a.ContactPhone, a.AddressLine1, a.AddressLine2, a.Landmark,
        a.City, a.State, a.Country, a.PinCode, a.IsDefault, a.CreatedAt, a.UpdatedAt);

    public static CustomerCreditResponse ToResponse(this CustomerCreditSetting? s, bool includeNotes) => s is null
        ? new CustomerCreditResponse(false, 0m, 0, null, false, null)
        : new CustomerCreditResponse(s.CreditAllowed, s.CreditLimit, s.PaymentDueDays, includeNotes ? s.CreditNotes : null, true, s.UpdatedAt);

    public static void Apply(this CustomerAddress address, AddressValues values)
    {
        address.Label = values.Label;
        address.ContactName = values.ContactName;
        address.ContactPhone = values.ContactPhone;
        address.AddressLine1 = values.AddressLine1;
        address.AddressLine2 = values.AddressLine2;
        address.Landmark = values.Landmark;
        address.City = values.City;
        address.State = values.State;
        address.Country = values.Country;
        address.PinCode = values.PinCode;
    }

    public static void Apply(this Customer customer, CustomerProfile p)
    {
        customer.CustomerName = p.CustomerName;
        customer.NormalizedName = p.NormalizedName;
        customer.MobileNumber = p.MobileNumber;
        customer.AlternateMobileNumber = p.AlternateMobileNumber;
        customer.WhatsAppNumber = p.WhatsAppNumber;
        customer.Email = p.Email;
        customer.CustomerTypeId = p.CustomerTypeId;
        customer.CompanyName = p.CompanyName;
        customer.Gstin = p.Gstin;
        customer.PanNumber = p.PanNumber;
        customer.BillingAddressLine1 = p.BillingAddressLine1;
        customer.BillingAddressLine2 = p.BillingAddressLine2;
        customer.City = p.City;
        customer.State = p.State;
        customer.Country = p.Country;
        customer.PinCode = p.PinCode;
        customer.Notes = p.Notes;
    }
}
