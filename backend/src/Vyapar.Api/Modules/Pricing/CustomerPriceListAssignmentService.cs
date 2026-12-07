using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Pricing.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Pricing;
using Vyapar.Domain.Entities.Pricing;
using static Vyapar.Api.Modules.Products.ProductCategoryService;

namespace Vyapar.Api.Modules.Pricing;

/// <summary>
/// Which price list a customer buys from in the active shop. Assigning from a date ends the current assignment the
/// day before (and cancels later ones it replaces); removing ends it. One active assignment per customer and date.
/// </summary>
public sealed class CustomerPriceListAssignmentService(
    ICustomerPricingRepository customerPricing,
    CustomerPricingSupport support,
    PricingContext context,
    PermissionGuard guard)
{
    public async Task<CustomerPriceListAssignmentsResponse> ListAsync(Guid customerId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.CustomerPricingView, cancellationToken);
        _ = await customerPricing.GetCustomerAsync(customerId, cancellationToken) ?? throw new ResourceNotFoundException("Customer not found.");
        var today = await context.TodayAsync(cancellationToken);
        var all = (await customerPricing.ListAssignmentsAsync(context.ShopId, customerId, cancellationToken)).Select(a => Map(a, today)).ToList();
        return new CustomerPriceListAssignmentsResponse(customerId, all.FirstOrDefault(a => a.IsCurrent), all);
    }

    public async Task<CustomerPriceListAssignmentsResponse> AssignAsync(Guid customerId, AssignCustomerPriceListRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.CustomerPriceListAssign, cancellationToken);
        var customer = await support.CustomerInShopAsync(customerId, cancellationToken);
        var list = await context.FindListAsync(request.PriceListId, cancellationToken);
        if (!list.IsActive)
        {
            throw new BusinessRuleViolationException("The price list is inactive.", "price_list_inactive");
        }

        var today = await context.TodayAsync(cancellationToken);
        var from = request.EffectiveFrom ?? today;
        var errors = new Dictionary<string, string[]>();
        CustomerPricingSupport.ValidateDates(from, request.EffectiveTo, today, startChanged: true, errors);
        ThrowIfAny(errors);
        var reason = Products.CatalogueText.Clean(request.Reason) ?? $"Assigned {list.PriceListCode}";
        var active = await customerPricing.ListActiveAssignmentsAsync(context.ShopId, customerId, cancellationToken);
        var current = active.FirstOrDefault(a => a.EffectiveFrom <= from && (a.EffectiveTo is null || a.EffectiveTo >= from));
        if (current is not null && current.PriceListId == list.PriceListId && current.EffectiveTo == request.EffectiveTo)
        {
            throw new BusinessRuleViolationException($"{list.PriceListName} is already assigned for these dates.", "already_assigned");
        }

        EndFrom(active, from, request.EffectiveTo, reason);
        var assignment = new CustomerPriceListAssignment
        {
            TenantId = context.TenantId,
            ShopId = context.ShopId,
            CustomerId = customer.CustomerId,
            PriceListId = list.PriceListId,
            EffectiveFrom = from,
            EffectiveTo = request.EffectiveTo,
            Reason = reason,
            CreatedByUserId = context.UserId,
        };
        customerPricing.Add(assignment);
        support.Record(CustomerPricingRuleKinds.PriceListAssignment, assignment.CustomerPriceListAssignmentId, CustomerPricingActions.Created, reason,
            current is null ? null : Snapshot(current), Snapshot(assignment), null, null, customerId, null, null, list.PriceListId);
        await customerPricing.SaveChangesAsync(cancellationToken);
        return await ListAsync(customerId, cancellationToken);
    }

    public async Task<CustomerPriceListAssignmentsResponse> RemoveAsync(Guid customerId, RemoveCustomerPriceListRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.CustomerPriceListAssign, cancellationToken);
        await support.CustomerInShopAsync(customerId, cancellationToken);
        var today = await context.TodayAsync(cancellationToken);
        var from = request.EffectiveFrom ?? today;
        if (from < today)
        {
            throw new RequestValidationException(nameof(request.EffectiveFrom), "The date must be today or later.");
        }

        var reason = CustomerPricingSupport.Reason(request.Reason, nameof(request.Reason));
        var active = await customerPricing.ListActiveAssignmentsAsync(context.ShopId, customerId, cancellationToken);
        if (EndFrom(active, from, null, reason) == 0)
        {
            throw new ResourceNotFoundException("The customer has no price list assignment to remove from this date.");
        }

        await customerPricing.SaveChangesAsync(cancellationToken);
        return await ListAsync(customerId, cancellationToken);
    }

    /// <summary>Ends assignments covering <paramref name="from"/> the day before, and deactivates later ones that the new range overlaps.</summary>
    private int EndFrom(List<CustomerPriceListAssignment> active, DateOnly from, DateOnly? newEnd, string reason)
    {
        var changed = 0;
        var now = DateTimeOffset.UtcNow;
        foreach (var a in active.Where(a => (a.EffectiveTo is null || a.EffectiveTo >= from) && (newEnd is null || a.EffectiveFrom <= newEnd)))
        {
            var before = Snapshot(a);
            if (a.EffectiveFrom >= from)
            {
                a.IsActive = false;
            }
            else
            {
                a.EffectiveTo = from.AddDays(-1);
            }

            a.UpdatedAt = now;
            support.Record(CustomerPricingRuleKinds.PriceListAssignment, a.CustomerPriceListAssignmentId, CustomerPricingActions.Ended, reason, before, Snapshot(a), null, null, a.CustomerId, null, null, a.PriceListId);
            changed++;
        }

        return changed;
    }

    private static object Snapshot(CustomerPriceListAssignment a) => new { a.PriceListId, a.EffectiveFrom, a.EffectiveTo, a.IsActive };

    private static CustomerPriceListAssignmentResponse Map(CustomerPriceListAssignment a, DateOnly today) => new(
        a.CustomerPriceListAssignmentId, a.CustomerId, a.PriceListId, a.PriceList.PriceListCode, a.PriceList.PriceListName, a.PriceList.CurrencyCode,
        a.EffectiveFrom, a.EffectiveTo, a.IsActive, a.IsEffectiveOn(today), a.Reason, a.CreatedAt);
}
