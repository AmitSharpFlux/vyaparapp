using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Pricing.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Pricing;
using Vyapar.Domain.Entities.Pricing;
using static Vyapar.Api.Modules.Products.ProductCategoryService;

namespace Vyapar.Api.Modules.Pricing;

/// <summary>
/// Pricing rules for customer types (fixed price, percentage or amount off the base price) per SKU and shop.
/// Overlapping rules need different priorities; rules that would make today's default price zero or negative are refused.
/// </summary>
public sealed class CustomerTypePricingService(
    ICustomerPricingRepository customerPricing,
    IPricingRepository pricing,
    CustomerPricingSupport support,
    PricingContext context,
    PermissionGuard guard)
{
    public async Task<IReadOnlyList<CustomerTypePriceResponse>> ListAsync(CustomerTypePriceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        await guard.RequireAsync(PermissionCodes.CustomerPricingView, cancellationToken);
        var today = await context.TodayAsync(cancellationToken);
        return (await customerPricing.ListTypePricesAsync(context.ShopId, query.CustomerTypeId, query.ProductSkuId, query.IncludeInactive, cancellationToken))
            .Select(r => Map(r, today)).ToList();
    }

    public async Task<CustomerTypePriceResponse> CreateAsync(CreateCustomerTypePriceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.CustomerTypePricingManage, cancellationToken);
        var today = await context.TodayAsync(cancellationToken);
        var errors = new Dictionary<string, string[]>();
        if (await customerPricing.GetCustomerTypeAsync(request.CustomerTypeId, cancellationToken) is not { IsActive: true })
        {
            Error(errors, nameof(request.CustomerTypeId), "Select an active customer type.");
        }

        var sku = await support.ActiveSkuAsync(request.ProductSkuId, errors, cancellationToken);
        var type = ValidateRule(request.RuleType, request.Value, request.Priority, errors);
        CustomerPricingSupport.ValidateQuantities(request.MinQuantity, request.MaxQuantity, sku, errors);
        var from = request.EffectiveFrom ?? today;
        CustomerPricingSupport.ValidateDates(from, request.EffectiveTo, today, startChanged: true, errors);
        ThrowIfAny(errors);
        var description = CustomerPricingSupport.Reason(request.Description, nameof(request.Description));
        var rule = new CustomerTypeSkuPrice
        {
            TenantId = context.TenantId,
            ShopId = context.ShopId,
            CustomerTypeId = request.CustomerTypeId,
            ProductSkuId = sku.ProductSkuId,
            RuleType = type!,
            CurrencyCode = (await context.SettingsAsync(cancellationToken)).CurrencyCode ?? "INR",
            Description = description,
            CreatedByUserId = context.UserId,
        };
        Apply(rule, type!, request.Value, request.MinQuantity, request.MaxQuantity, request.Priority ?? 100, from, request.EffectiveTo);
        await ValidateAgainstDefaultPriceAsync(rule, today, cancellationToken);
        await RejectOverlapAsync(rule, cancellationToken);
        customerPricing.Add(rule);
        support.Record(CustomerPricingRuleKinds.CustomerTypePrice, rule.CustomerTypeSkuPriceId, CustomerPricingActions.Created, description, null, Snapshot(rule), null, rule.FixedPrice, null, rule.CustomerTypeId, rule.ProductSkuId);
        await customerPricing.SaveChangesAsync(cancellationToken);
        return await ResponseAsync(rule.CustomerTypeSkuPriceId, cancellationToken);
    }

    public async Task<CustomerTypePriceResponse> UpdateAsync(Guid id, UpdateCustomerTypePriceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.CustomerTypePricingManage, cancellationToken);
        var rule = await FindAsync(id, cancellationToken);
        var today = await context.TodayAsync(cancellationToken);
        var errors = new Dictionary<string, string[]>();
        var type = ValidateRule(request.RuleType, request.Value, request.Priority, errors);
        CustomerPricingSupport.ValidateQuantities(request.MinQuantity, request.MaxQuantity, rule.Sku, errors);
        CustomerPricingSupport.ValidateDates(request.EffectiveFrom, request.EffectiveTo, today, request.EffectiveFrom != rule.EffectiveFrom, errors);
        ThrowIfAny(errors);
        var description = CustomerPricingSupport.Reason(request.Description, nameof(request.Description));
        var reason = CustomerPricingSupport.Reason(request.Reason, nameof(request.Reason));
        var before = Snapshot(rule);
        var previousPrice = rule.FixedPrice;
        rule.RuleType = type!;
        rule.Description = description;
        Apply(rule, type!, request.Value, request.MinQuantity, request.MaxQuantity, request.Priority ?? rule.Priority, request.EffectiveFrom, request.EffectiveTo);
        rule.UpdatedAt = DateTimeOffset.UtcNow;
        await ValidateAgainstDefaultPriceAsync(rule, today, cancellationToken);
        if (rule.IsActive)
        {
            await RejectOverlapAsync(rule, cancellationToken);
        }

        support.Record(CustomerPricingRuleKinds.CustomerTypePrice, rule.CustomerTypeSkuPriceId, CustomerPricingActions.Updated, reason, before, Snapshot(rule), previousPrice, rule.FixedPrice, null, rule.CustomerTypeId, rule.ProductSkuId);
        await customerPricing.SaveChangesAsync(cancellationToken);
        return await ResponseAsync(rule.CustomerTypeSkuPriceId, cancellationToken);
    }

    public async Task<CustomerTypePriceResponse> SetActivationAsync(Guid id, SetRuleActivationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.CustomerTypePricingManage, cancellationToken);
        var rule = await FindAsync(id, cancellationToken);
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

            support.Record(CustomerPricingRuleKinds.CustomerTypePrice, rule.CustomerTypeSkuPriceId, rule.IsActive ? CustomerPricingActions.Reactivated : CustomerPricingActions.Deactivated,
                reason, before, Snapshot(rule), rule.FixedPrice, rule.IsActive ? rule.FixedPrice : null, null, rule.CustomerTypeId, rule.ProductSkuId);
            await customerPricing.SaveChangesAsync(cancellationToken);
        }

        return await ResponseAsync(rule.CustomerTypeSkuPriceId, cancellationToken);
    }

    private static string? ValidateRule(string? ruleType, decimal value, int? priority, Dictionary<string, string[]> errors)
    {
        var type = ruleType?.Trim().ToLowerInvariant();
        switch (type)
        {
            case CustomerTypeRuleTypes.FixedPrice:
                if (PricingRules.PriceProblem(value) is { } priceProblem)
                {
                    Error(errors, "Value", priceProblem);
                }

                break;
            case CustomerTypeRuleTypes.PercentageDiscount:
                if (value <= 0 || value >= 100 || decimal.Round(value, 2) != value)
                {
                    Error(errors, "Value", "Enter a percentage greater than 0 and less than 100, with at most 2 decimals.");
                }

                break;
            case CustomerTypeRuleTypes.AmountDiscount:
                if (value <= 0 || value > PricingRules.MaxPrice || decimal.Round(value, 2) != value)
                {
                    Error(errors, "Value", "Enter a discount amount greater than 0 with at most 2 decimals.");
                }

                break;
            default:
                Error(errors, "RuleType", "Use fixed_price, percentage_discount or amount_discount.");
                break;
        }

        if (priority is < 1 or > 1000)
        {
            Error(errors, "Priority", "Use a priority from 1 (strongest) to 1000.");
        }

        return type;
    }

    private static void Apply(CustomerTypeSkuPrice rule, string type, decimal value, decimal? min, decimal? max, int priority, DateOnly from, DateOnly? to)
    {
        rule.FixedPrice = type == CustomerTypeRuleTypes.FixedPrice ? value : null;
        rule.DiscountPercent = type == CustomerTypeRuleTypes.PercentageDiscount ? value : null;
        rule.DiscountAmount = type == CustomerTypeRuleTypes.AmountDiscount ? value : null;
        rule.MinQuantity = min;
        rule.MaxQuantity = max;
        rule.Priority = priority;
        rule.EffectiveFrom = from;
        rule.EffectiveTo = to;
    }

    /// <summary>An amount discount at or above today's default price would give zero or less: refused now (the engine also guards later).</summary>
    private async Task ValidateAgainstDefaultPriceAsync(CustomerTypeSkuPrice rule, DateOnly today, CancellationToken cancellationToken)
    {
        if (rule.RuleType != CustomerTypeRuleTypes.AmountDiscount)
        {
            return;
        }

        var list = await pricing.FindDefaultPriceListAsync(context.ShopId, today, cancellationToken);
        var item = list is null ? null : await pricing.FindEffectiveItemAsync(list.PriceListId, rule.ProductSkuId, today, cancellationToken);
        if (item is not null && item.SellingPrice - rule.DiscountAmount!.Value <= 0)
        {
            throw new RequestValidationException("Value", $"A discount of {rule.DiscountAmount:0.00} would make today's default price ({item.SellingPrice:0.00}) zero or negative.");
        }
    }

    /// <summary>Overlapping active rules (same type, SKU, dates and quantities) must have different priorities.</summary>
    private async Task RejectOverlapAsync(CustomerTypeSkuPrice rule, CancellationToken cancellationToken)
    {
        var others = (await customerPricing.ListActiveTypePricesAsync(rule.ShopId, rule.CustomerTypeId, rule.ProductSkuId, cancellationToken))
            .Where(o => o.CustomerTypeSkuPriceId != rule.CustomerTypeSkuPriceId && o.Priority == rule.Priority
                && CustomerPricingSupport.DatesOverlap(o.EffectiveFrom, o.EffectiveTo, rule.EffectiveFrom, rule.EffectiveTo)
                && CustomerPricingSupport.QuantitiesOverlap(o.MinQuantity, o.MaxQuantity, rule.MinQuantity, rule.MaxQuantity))
            .ToList();
        if (others.Count > 0)
        {
            throw new BusinessRuleViolationException(
                $"Another active rule for this customer type and SKU with priority {rule.Priority} covers the same dates and quantities. Give one of them a different priority, or change the dates or quantities.",
                "rule_conflict",
                others.Select(o => new { o.CustomerTypeSkuPriceId, o.RuleType, o.Priority, o.MinQuantity, o.MaxQuantity, o.EffectiveFrom, o.EffectiveTo }));
        }
    }

    private async Task<CustomerTypeSkuPrice> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        var rule = await customerPricing.GetTypePriceAsync(id, cancellationToken);
        return rule is null || rule.ShopId != context.ShopId ? throw new ResourceNotFoundException("Customer type price not found.") : rule;
    }

    private async Task<CustomerTypePriceResponse> ResponseAsync(Guid id, CancellationToken cancellationToken) =>
        Map(await customerPricing.GetTypePriceAsync(id, cancellationToken) ?? throw new ResourceNotFoundException("Customer type price not found."), await context.TodayAsync(cancellationToken));

    private static object Snapshot(CustomerTypeSkuPrice r) =>
        new { r.RuleType, r.FixedPrice, r.DiscountPercent, r.DiscountAmount, r.CurrencyCode, r.MinQuantity, r.MaxQuantity, r.Priority, r.EffectiveFrom, r.EffectiveTo, r.IsActive, r.Description };

    private static CustomerTypePriceResponse Map(CustomerTypeSkuPrice r, DateOnly today) => new(
        r.CustomerTypeSkuPriceId, r.CustomerTypeId, r.CustomerType.TypeName, PricingRules.Summary(r.Sku), r.RuleType, r.FixedPrice, r.DiscountPercent, r.DiscountAmount,
        r.CurrencyCode, r.MinQuantity, r.MaxQuantity, r.Priority, r.EffectiveFrom, r.EffectiveTo, r.Description, r.IsActive,
        r.IsActive && r.EffectiveFrom <= today && (r.EffectiveTo is null || r.EffectiveTo >= today), r.CreatedAt, r.UpdatedAt);
}
