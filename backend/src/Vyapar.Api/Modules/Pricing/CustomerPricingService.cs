using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Pricing.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Pricing;
using Vyapar.Domain.Entities.Pricing;
using static Vyapar.Api.Modules.Products.ProductCategoryService;

namespace Vyapar.Api.Modules.Pricing;

/// <summary>
/// Customer-specific SKU prices in the active shop. They never change the standard price list. Rules of one
/// customer and SKU may not overlap in dates and quantities; every change is recorded in customer pricing history.
/// </summary>
public sealed class CustomerPricingService(
    ICustomerPricingRepository customerPricing,
    CustomerPricingSupport support,
    PricingEngineService engine,
    PricingContext context,
    PermissionGuard guard)
{
    public async Task<IReadOnlyList<CustomerSkuPriceResponse>> ListAsync(Guid customerId, bool includeInactive, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.CustomerPricingView, cancellationToken);
        _ = await customerPricing.GetCustomerAsync(customerId, cancellationToken) ?? throw new ResourceNotFoundException("Customer not found.");
        var today = await context.TodayAsync(cancellationToken);
        var rules = await customerPricing.ListCustomerPricesAsync(context.ShopId, customerId, includeInactive, cancellationToken);
        var standard = await engine.StandardPricesAsync(customerId, rules.Select(r => r.ProductSkuId).Distinct().ToList(), today, cancellationToken);
        return rules.Select(r => Map(r, today, standard.GetValueOrDefault(r.ProductSkuId))).ToList();
    }

    public async Task<CustomerSkuPriceResponse> CreateAsync(Guid customerId, CreateCustomerPriceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.CustomerPricingManage, cancellationToken);
        var customer = await support.CustomerInShopAsync(customerId, cancellationToken);
        var today = await context.TodayAsync(cancellationToken);
        var errors = new Dictionary<string, string[]>();
        var sku = await support.ActiveSkuAsync(request.ProductSkuId, errors, cancellationToken);
        if (PricingRules.PriceProblem(request.SellingPrice) is { } problem)
        {
            Error(errors, nameof(request.SellingPrice), problem);
        }

        CustomerPricingSupport.ValidateQuantities(request.MinQuantity, request.MaxQuantity, sku, errors);
        var from = request.EffectiveFrom ?? today;
        CustomerPricingSupport.ValidateDates(from, request.EffectiveTo, today, startChanged: true, errors);
        ThrowIfAny(errors);
        var reason = CustomerPricingSupport.Reason(request.Reason, nameof(request.Reason));
        var rule = new CustomerSkuPrice
        {
            TenantId = context.TenantId,
            ShopId = context.ShopId,
            CustomerId = customer.CustomerId,
            ProductSkuId = sku.ProductSkuId,
            SellingPrice = request.SellingPrice,
            CurrencyCode = (await context.SettingsAsync(cancellationToken)).CurrencyCode ?? "INR",
            MinQuantity = request.MinQuantity,
            MaxQuantity = request.MaxQuantity,
            EffectiveFrom = from,
            EffectiveTo = request.EffectiveTo,
            Reason = reason,
            CreatedByUserId = context.UserId,
        };
        await RejectOverlapAsync(rule, cancellationToken);
        customerPricing.Add(rule);
        support.Record(CustomerPricingRuleKinds.CustomerSkuPrice, rule.CustomerSkuPriceId, CustomerPricingActions.Created, reason, null, Snapshot(rule), null, rule.SellingPrice, rule.CustomerId, null, rule.ProductSkuId);
        await customerPricing.SaveChangesAsync(cancellationToken);
        return await ResponseAsync(rule.CustomerSkuPriceId, cancellationToken);
    }

    public async Task<CustomerSkuPriceResponse> UpdateAsync(Guid customerSkuPriceId, UpdateCustomerPriceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.CustomerPricingManage, cancellationToken);
        var rule = await FindAsync(customerSkuPriceId, cancellationToken);
        var today = await context.TodayAsync(cancellationToken);
        var errors = new Dictionary<string, string[]>();
        if (PricingRules.PriceProblem(request.SellingPrice) is { } problem)
        {
            Error(errors, nameof(request.SellingPrice), problem);
        }

        CustomerPricingSupport.ValidateQuantities(request.MinQuantity, request.MaxQuantity, rule.Sku, errors);
        CustomerPricingSupport.ValidateDates(request.EffectiveFrom, request.EffectiveTo, today, request.EffectiveFrom != rule.EffectiveFrom, errors);
        ThrowIfAny(errors);
        var reason = CustomerPricingSupport.Reason(request.Reason, nameof(request.Reason));
        var before = Snapshot(rule);
        var previousPrice = rule.SellingPrice;
        rule.SellingPrice = request.SellingPrice;
        rule.MinQuantity = request.MinQuantity;
        rule.MaxQuantity = request.MaxQuantity;
        rule.EffectiveFrom = request.EffectiveFrom;
        rule.EffectiveTo = request.EffectiveTo;
        rule.Reason = reason;
        rule.UpdatedAt = DateTimeOffset.UtcNow;
        if (rule.IsActive)
        {
            await RejectOverlapAsync(rule, cancellationToken);
        }

        support.Record(CustomerPricingRuleKinds.CustomerSkuPrice, rule.CustomerSkuPriceId, CustomerPricingActions.Updated, reason, before, Snapshot(rule), previousPrice, rule.SellingPrice, rule.CustomerId, null, rule.ProductSkuId);
        await customerPricing.SaveChangesAsync(cancellationToken);
        return await ResponseAsync(rule.CustomerSkuPriceId, cancellationToken);
    }

    public async Task<CustomerSkuPriceResponse> SetActivationAsync(Guid customerSkuPriceId, SetRuleActivationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.CustomerPricingManage, cancellationToken);
        var rule = await FindAsync(customerSkuPriceId, cancellationToken);
        var reason = CustomerPricingSupport.Reason(request.Reason, nameof(request.Reason));
        if (rule.IsActive != request.IsActive)
        {
            var before = Snapshot(rule);
            rule.IsActive = request.IsActive;
            rule.UpdatedAt = DateTimeOffset.UtcNow;
            if (rule.IsActive)
            {
                await RejectOverlapAsync(rule, cancellationToken);
            }

            support.Record(CustomerPricingRuleKinds.CustomerSkuPrice, rule.CustomerSkuPriceId, rule.IsActive ? CustomerPricingActions.Reactivated : CustomerPricingActions.Deactivated,
                reason, before, Snapshot(rule), rule.SellingPrice, rule.IsActive ? rule.SellingPrice : null, rule.CustomerId, null, rule.ProductSkuId);
            await customerPricing.SaveChangesAsync(cancellationToken);
        }

        return await ResponseAsync(rule.CustomerSkuPriceId, cancellationToken);
    }

    private async Task<CustomerSkuPrice> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        var rule = await customerPricing.GetCustomerPriceAsync(id, cancellationToken);
        return rule is null || rule.ShopId != context.ShopId ? throw new ResourceNotFoundException("Customer price not found.") : rule;
    }

    /// <summary>Refuses a rule whose dates and quantities overlap another active rule of the same customer and SKU.</summary>
    private async Task RejectOverlapAsync(CustomerSkuPrice rule, CancellationToken cancellationToken)
    {
        var others = (await customerPricing.ListActiveCustomerPricesAsync(rule.ShopId, rule.CustomerId, rule.ProductSkuId, cancellationToken))
            .Where(o => o.CustomerSkuPriceId != rule.CustomerSkuPriceId
                && CustomerPricingSupport.DatesOverlap(o.EffectiveFrom, o.EffectiveTo, rule.EffectiveFrom, rule.EffectiveTo)
                && CustomerPricingSupport.QuantitiesOverlap(o.MinQuantity, o.MaxQuantity, rule.MinQuantity, rule.MaxQuantity))
            .ToList();
        if (others.Count > 0)
        {
            throw new BusinessRuleViolationException(
                "Another active special price for this customer and SKU covers the same dates and quantities. Change its dates or quantities, or deactivate it.",
                "rule_conflict",
                others.Select(o => new { o.CustomerSkuPriceId, o.SellingPrice, o.MinQuantity, o.MaxQuantity, o.EffectiveFrom, o.EffectiveTo }));
        }
    }

    private async Task<CustomerSkuPriceResponse> ResponseAsync(Guid id, CancellationToken cancellationToken)
    {
        var rule = await customerPricing.GetCustomerPriceAsync(id, cancellationToken) ?? throw new ResourceNotFoundException("Customer price not found.");
        var today = await context.TodayAsync(cancellationToken);
        var standard = await engine.StandardPricesAsync(rule.CustomerId, [rule.ProductSkuId], today, cancellationToken);
        return Map(rule, today, standard.GetValueOrDefault(rule.ProductSkuId));
    }

    private static object Snapshot(CustomerSkuPrice r) => new { r.SellingPrice, r.CurrencyCode, r.MinQuantity, r.MaxQuantity, r.EffectiveFrom, r.EffectiveTo, r.IsActive, r.Reason };

    private static CustomerSkuPriceResponse Map(CustomerSkuPrice r, DateOnly today, ListPrice? standard) => new(
        r.CustomerSkuPriceId, r.CustomerId, PricingRules.Summary(r.Sku), r.SellingPrice, r.CurrencyCode, r.MinQuantity, r.MaxQuantity,
        r.EffectiveFrom, r.EffectiveTo, r.Reason, r.IsActive,
        r.IsActive && r.EffectiveFrom <= today && (r.EffectiveTo is null || r.EffectiveTo >= today),
        standard?.Price, standard?.PriceListCode, r.CreatedAt, r.UpdatedAt);
}
