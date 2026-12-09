using System.Globalization;
using Microsoft.Extensions.Options;
using Vyapar.Api.Configuration;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Customers.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Application.Common.Models;
using Vyapar.Application.Customers;
using Vyapar.Domain.Entities.Customers;
using Vyapar.Application.Caching;

namespace Vyapar.Api.Modules.Customers;

/// <summary>
/// Customer create/read/update, search, activation and shop linking. Customers belong to the tenant resolved
/// from the caller's membership and are linked to the shop they were created in.
/// </summary>
public sealed class CustomerService(
    ICustomerRepository customers,
    CustomerDuplicateDetector duplicates,
    PermissionGuard guard,
    ITenantContext tenant,
    IOptions<CustomerOptions> options,
    ITenantCache cache)
{
    public const string PossibleDuplicateCode = "possible_duplicate";

    public async Task<IReadOnlyList<CustomerTypeResponse>> ListTypesAsync(CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.CustomersView, cancellationToken);
        return await cache.GetOrCreateAsync("customer-types:active", [CacheRegion.MasterData], perShop: false,
            async ct => (IReadOnlyList<CustomerTypeResponse>)(await customers.ListTypesAsync(activeOnly: true, ct)).Select(t => t.ToResponse()).ToList(), cancellationToken);
    }

    public async Task<PagedResult<CustomerListItemResponse>> SearchAsync(CustomerSearchRequest request, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.CustomersView, cancellationToken);
        var criteria = ToCriteria(request);
        var (items, total) = await customers.SearchAsync(criteria, cancellationToken);
        return new PagedResult<CustomerListItemResponse>(items.Select(c => c.ToListItem()).ToList(), criteria.Page, criteria.PageSize, total);
    }

    public async Task<CustomerResponse> GetAsync(Guid customerId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.CustomersView, cancellationToken);
        return await ToResponseAsync(await FindAsync(customerId, cancellationToken), cancellationToken);
    }

    public async Task<IReadOnlyList<PossibleDuplicateResponse>> CheckDuplicatesAsync(DuplicateCheckRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.CustomersView, cancellationToken);
        var name = CustomerValidator.Clean(request.CustomerName);
        var probe = new DuplicateProbe(
            name is null ? null : CustomerValidator.NormalizeName(name),
            Vyapar.Domain.Validation.PhoneNumberNormalizer.Normalize(request.MobileNumber),
            Vyapar.Domain.Validation.PhoneNumberNormalizer.Normalize(request.AlternateMobileNumber),
            Vyapar.Domain.Validation.PhoneNumberNormalizer.Normalize(request.WhatsAppNumber),
            CustomerValidator.Clean(request.Gstin)?.ToUpperInvariant(),
            CustomerValidator.Clean(request.Email)?.ToLowerInvariant(),
            CustomerValidator.Clean(request.PinCode)?.ToUpperInvariant(),
            request.ExcludeCustomerId);
        return await duplicates.FindAsync(probe, cancellationToken);
    }

    public async Task<CustomerResponse> CreateAsync(CreateCustomerRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.CustomersCreate, cancellationToken);
        var profile = CustomerValidator.Validate(request, await ValidTypeIdsAsync(cancellationToken));
        var delivery = request.DeliveryAddress is null ? null : CustomerValidator.ValidateAddress(request.DeliveryAddress);
        await RejectDuplicatesAsync(DuplicateProbe.From(profile), request.ConfirmDuplicate, cancellationToken);

        var number = await customers.ReserveCustomerNumbersAsync(1, cancellationToken);
        var customer = NewCustomer(profile, FormatCode(number));
        customers.Add(customer);
        customers.AddShopMapping(new CustomerShopMapping { TenantId = customer.TenantId, CustomerId = customer.CustomerId, ShopId = CurrentShopId });
        if (delivery is not null)
        {
            var address = new CustomerAddress { TenantId = customer.TenantId, CustomerId = customer.CustomerId, AddressLine1 = delivery.AddressLine1, City = delivery.City, State = delivery.State, Country = delivery.Country, PinCode = delivery.PinCode, IsDefault = true };
            address.Apply(delivery);
            customers.AddAddress(address);
        }

        await customers.SaveChangesAsync(cancellationToken);
        return await GetAsync(customer.CustomerId, cancellationToken);
    }

    public async Task<CustomerResponse> UpdateAsync(Guid customerId, UpdateCustomerRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.CustomersUpdate, cancellationToken);
        var customer = await FindAsync(customerId, cancellationToken);
        var profile = CustomerValidator.Validate(request, await ValidTypeIdsAsync(cancellationToken, customer.CustomerTypeId));
        await RejectDuplicatesAsync(DuplicateProbe.From(profile, customerId), request.ConfirmDuplicate, cancellationToken);
        var typeChanged = customer.CustomerTypeId != profile.CustomerTypeId;
        customer.Apply(profile);
        customer.UpdatedAt = DateTimeOffset.UtcNow;
        await customers.SaveChangesAsync(cancellationToken);
        if (typeChanged)
        {
            // Types are read untracked, so EF clears the navigation when the FK changes; reload to get the new type.
            customer = await FindAsync(customerId, cancellationToken);
        }

        return await ToResponseAsync(customer, cancellationToken);
    }

    public async Task<CustomerResponse> SetActivationAsync(Guid customerId, bool isActive, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.CustomersDelete, cancellationToken);
        var customer = await FindAsync(customerId, cancellationToken);
        if (customer.IsActive != isActive)
        {
            customer.IsActive = isActive;
            customer.UpdatedAt = DateTimeOffset.UtcNow;
            await customers.SaveChangesAsync(cancellationToken);
        }

        return await ToResponseAsync(customer, cancellationToken);
    }

    /// <summary>Makes an existing customer of the business available in the active shop (instead of creating a duplicate).</summary>
    public async Task<CustomerResponse> LinkToCurrentShopAsync(Guid customerId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.CustomersCreate, cancellationToken);
        var customer = await FindAsync(customerId, cancellationToken);
        if (!customer.ShopMappings.Any(m => m.ShopId == CurrentShopId))
        {
            var mapping = new CustomerShopMapping { TenantId = customer.TenantId, CustomerId = customer.CustomerId, ShopId = CurrentShopId };
            customers.AddShopMapping(mapping);
            await customers.SaveChangesAsync(cancellationToken);
        }

        return await ToResponseAsync(customer, cancellationToken);
    }

    internal CustomerSearchCriteria ToCriteria(CustomerSearchRequest request, int? pageSizeOverride = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        var sort = request.SortBy switch
        {
            "code" => CustomerSortField.Code,
            "createdAt" => CustomerSortField.CreatedAt,
            "updatedAt" => CustomerSortField.UpdatedAt,
            _ => CustomerSortField.Name,
        };
        return new CustomerSearchCriteria(
            CustomerValidator.Clean(request.Search),
            request.CustomerTypeId,
            request.IsActive,
            request.Scope == "all" ? null : CurrentShopId,
            sort,
            request.SortDirection == "desc",
            Math.Max(1, request.Page),
            pageSizeOverride ?? Math.Clamp(request.PageSize, 1, 100));
    }

    internal async Task<IReadOnlySet<Guid>> ValidTypeIdsAsync(CancellationToken cancellationToken, Guid? alsoAllow = null)
    {
        var ids = (await customers.ListTypesAsync(activeOnly: true, cancellationToken)).Select(t => t.CustomerTypeId).ToHashSet();
        if (alsoAllow is Guid current)
        {
            ids.Add(current); // keep a customer's existing type valid even if that type was retired
        }

        return ids;
    }

    internal Customer NewCustomer(CustomerProfile profile, string code)
    {
        var customer = new Customer
        {
            TenantId = tenant.CurrentTenantId!.Value,
            CustomerCode = code,
            CustomerName = profile.CustomerName,
            NormalizedName = profile.NormalizedName,
            MobileNumber = profile.MobileNumber,
            BillingAddressLine1 = profile.BillingAddressLine1,
            City = profile.City,
            State = profile.State,
            Country = profile.Country,
            PinCode = profile.PinCode,
            CreatedByUserId = tenant.CurrentUserId,
        };
        customer.Apply(profile);
        return customer;
    }

    internal string FormatCode(long number) =>
        options.Value.CodePrefix + number.ToString(CultureInfo.InvariantCulture).PadLeft(options.Value.CodeDigits, '0');

    internal Guid CurrentShopId => tenant.CurrentShopId ?? throw new PermissionDeniedException("Select a business before performing this action.");

    private async Task RejectDuplicatesAsync(DuplicateProbe probe, bool confirmed, CancellationToken cancellationToken)
    {
        if (confirmed)
        {
            return;
        }

        var matches = await duplicates.FindAsync(probe, cancellationToken);
        if (matches.Count > 0)
        {
            throw new BusinessRuleViolationException(
                "Possible duplicate customers found. Review them, then resend with confirmDuplicate = true to save anyway.",
                PossibleDuplicateCode,
                matches);
        }
    }

    private async Task<Customer> FindAsync(Guid customerId, CancellationToken cancellationToken) =>
        await customers.GetAsync(customerId, includeDetails: true, cancellationToken)
        ?? throw new ResourceNotFoundException("Customer not found.");

    private async Task<CustomerResponse> ToResponseAsync(Customer customer, CancellationToken cancellationToken) =>
        customer.ToResponse(tenant.CurrentShopId, await guard.HasAsync(PermissionCodes.CustomersCreditManage, cancellationToken));
}
