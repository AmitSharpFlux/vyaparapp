using Microsoft.Extensions.Options;
using Vyapar.Api.Configuration;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Customers.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Customers;
using Vyapar.Domain.Entities.Customers;

namespace Vyapar.Api.Modules.Customers;

/// <summary>
/// Delivery addresses. A customer has at most one default (enforced by a partial unique index); the first address
/// becomes the default, and deleting the default promotes the oldest remaining address. Orders will pick from these.
/// </summary>
public sealed class CustomerAddressService(ICustomerRepository customers, PermissionGuard guard, IOptions<CustomerOptions> options)
{
    public async Task<IReadOnlyList<CustomerAddressResponse>> ListAsync(Guid customerId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.CustomersView, cancellationToken);
        return Ordered(await FindCustomerAsync(customerId, cancellationToken));
    }

    public async Task<CustomerAddressResponse> AddAsync(Guid customerId, CustomerAddressRequest request, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.CustomersUpdate, cancellationToken);
        var customer = await FindCustomerAsync(customerId, cancellationToken);
        var values = CustomerValidator.ValidateAddress(request);
        if (customer.Addresses.Count >= options.Value.MaxDeliveryAddresses)
        {
            throw new BusinessRuleViolationException($"A customer can have at most {options.Value.MaxDeliveryAddresses} delivery addresses.");
        }

        var makeDefault = request.IsDefault || customer.Addresses.Count == 0;
        if (makeDefault)
        {
            await ClearDefaultAsync(customer, cancellationToken);
        }

        var address = new CustomerAddress
        {
            TenantId = customer.TenantId,
            CustomerId = customer.CustomerId,
            AddressLine1 = values.AddressLine1,
            City = values.City,
            State = values.State,
            Country = values.Country,
            PinCode = values.PinCode,
            IsDefault = makeDefault,
        };
        address.Apply(values);
        customers.AddAddress(address);
        await TouchAndSaveAsync(customer, cancellationToken);
        return address.ToResponse();
    }

    public async Task<CustomerAddressResponse> UpdateAsync(Guid customerId, Guid addressId, CustomerAddressRequest request, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.CustomersUpdate, cancellationToken);
        var customer = await FindCustomerAsync(customerId, cancellationToken);
        var address = FindAddress(customer, addressId);
        var values = CustomerValidator.ValidateAddress(request);
        if (request.IsDefault && !address.IsDefault)
        {
            await ClearDefaultAsync(customer, cancellationToken);
            address.IsDefault = true;
        }

        address.Apply(values);
        address.UpdatedAt = DateTimeOffset.UtcNow;
        await TouchAndSaveAsync(customer, cancellationToken);
        return address.ToResponse();
    }

    public async Task<IReadOnlyList<CustomerAddressResponse>> SetDefaultAsync(Guid customerId, Guid addressId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.CustomersUpdate, cancellationToken);
        var customer = await FindCustomerAsync(customerId, cancellationToken);
        var address = FindAddress(customer, addressId);
        if (!address.IsDefault)
        {
            await ClearDefaultAsync(customer, cancellationToken);
            address.IsDefault = true;
            address.UpdatedAt = DateTimeOffset.UtcNow;
            await TouchAndSaveAsync(customer, cancellationToken);
        }

        return Ordered(customer);
    }

    public async Task<IReadOnlyList<CustomerAddressResponse>> DeleteAsync(Guid customerId, Guid addressId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.CustomersUpdate, cancellationToken);
        var customer = await FindCustomerAsync(customerId, cancellationToken);
        var address = FindAddress(customer, addressId);
        customers.RemoveAddress(address);
        customer.Addresses.Remove(address);
        if (address.IsDefault)
        {
            // Delete first so the partial unique index never sees two defaults.
            await customers.SaveChangesAsync(cancellationToken);
            var next = customer.Addresses.OrderBy(a => a.CreatedAt).FirstOrDefault();
            if (next is not null)
            {
                next.IsDefault = true;
                next.UpdatedAt = DateTimeOffset.UtcNow;
            }
        }

        await TouchAndSaveAsync(customer, cancellationToken);
        return Ordered(customer);
    }

    private async Task ClearDefaultAsync(Customer customer, CancellationToken cancellationToken)
    {
        var current = customer.Addresses.FirstOrDefault(a => a.IsDefault);
        if (current is not null)
        {
            current.IsDefault = false;
            current.UpdatedAt = DateTimeOffset.UtcNow;
            await customers.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task TouchAndSaveAsync(Customer customer, CancellationToken cancellationToken)
    {
        customer.UpdatedAt = DateTimeOffset.UtcNow;
        await customers.SaveChangesAsync(cancellationToken);
    }

    private static List<CustomerAddressResponse> Ordered(Customer customer) =>
        customer.Addresses.OrderByDescending(a => a.IsDefault).ThenBy(a => a.CreatedAt).Select(a => a.ToResponse()).ToList();

    private static CustomerAddress FindAddress(Customer customer, Guid addressId) =>
        customer.Addresses.SingleOrDefault(a => a.CustomerAddressId == addressId)
        ?? throw new ResourceNotFoundException("Delivery address not found.");

    private async Task<Customer> FindCustomerAsync(Guid customerId, CancellationToken cancellationToken) =>
        await customers.GetAsync(customerId, includeDetails: true, cancellationToken)
        ?? throw new ResourceNotFoundException("Customer not found.");
}
