using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Customers.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Application.Customers;
using Vyapar.Domain.Entities.Customers;

namespace Vyapar.Api.Modules.Customers;

/// <summary>
/// Customer credit configuration only: no balances or payment collection. Credit is off unless explicitly
/// allowed. Changes require <c>customers.credit.manage</c>; internal notes are hidden from everyone else.
/// </summary>
public sealed class CustomerCreditService(ICustomerRepository customers, PermissionGuard guard, ITenantContext tenant)
{
    public const decimal MaxCreditLimit = 9_999_999_999_999_999.99m;

    public async Task<CustomerCreditResponse> GetAsync(Guid customerId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.CustomersView, cancellationToken);
        var customer = await FindAsync(customerId, cancellationToken);
        return customer.CreditSetting.ToResponse(await guard.HasAsync(PermissionCodes.CustomersCreditManage, cancellationToken));
    }

    public async Task<CustomerCreditResponse> UpdateAsync(Guid customerId, UpdateCustomerCreditRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.CustomersCreditManage, cancellationToken);
        var customer = await FindAsync(customerId, cancellationToken);
        Validate(request);

        var setting = customer.CreditSetting;
        if (setting is null)
        {
            setting = new CustomerCreditSetting { TenantId = customer.TenantId, CustomerId = customer.CustomerId };
            customers.AddCreditSetting(setting);
            customer.CreditSetting = setting;
        }

        setting.CreditAllowed = request.CreditAllowed;
        setting.CreditLimit = request.CreditLimit;
        setting.PaymentDueDays = request.PaymentDueDays;
        setting.CreditNotes = CustomerValidator.Clean(request.CreditNotes);
        setting.UpdatedByUserId = tenant.CurrentUserId;
        setting.UpdatedAt = DateTimeOffset.UtcNow;
        await customers.SaveChangesAsync(cancellationToken);
        return setting.ToResponse(includeNotes: true);
    }

    private static void Validate(UpdateCustomerCreditRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        if (request.CreditLimit < 0)
        {
            errors[nameof(request.CreditLimit)] = ["Credit limit cannot be negative."];
        }
        else if (request.CreditLimit > MaxCreditLimit)
        {
            errors[nameof(request.CreditLimit)] = ["Credit limit is too large."];
        }
        else if (decimal.Round(request.CreditLimit, 2) != request.CreditLimit)
        {
            errors[nameof(request.CreditLimit)] = ["Credit limit can have at most 2 decimal places."];
        }
        else if (request.CreditAllowed && request.CreditLimit == 0)
        {
            errors[nameof(request.CreditLimit)] = ["Set a credit limit greater than zero when credit is allowed."];
        }

        if (request.PaymentDueDays is < 0 or > 365)
        {
            errors[nameof(request.PaymentDueDays)] = ["Payment due days must be between 0 and 365."];
        }

        if (request.CreditNotes is { Length: > 1000 })
        {
            errors[nameof(request.CreditNotes)] = ["Must be at most 1000 characters."];
        }

        if (errors.Count > 0)
        {
            throw new RequestValidationException(errors);
        }
    }

    private async Task<Customer> FindAsync(Guid customerId, CancellationToken cancellationToken) =>
        await customers.GetAsync(customerId, includeDetails: true, cancellationToken)
        ?? throw new ResourceNotFoundException("Customer not found.");
}
