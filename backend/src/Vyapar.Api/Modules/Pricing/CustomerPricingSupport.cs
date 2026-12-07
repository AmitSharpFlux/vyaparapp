using System.Text.Json;
using Vyapar.Api.Modules.Products;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Pricing;
using Vyapar.Domain.Entities.Customers;
using Vyapar.Domain.Entities.Pricing;
using Vyapar.Domain.Entities.Products;
using static Vyapar.Api.Modules.Products.ProductCategoryService;

namespace Vyapar.Api.Modules.Pricing;

/// <summary>Validation and auditing shared by customer, customer-type and assignment pricing.</summary>
public sealed class CustomerPricingSupport(ICustomerPricingRepository customerPricing, IPricingRepository pricing, PricingContext context)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>The customer, which must exist and be linked to the active shop.</summary>
    public async Task<Customer> CustomerInShopAsync(Guid customerId, CancellationToken cancellationToken)
    {
        var customer = await customerPricing.GetCustomerAsync(customerId, cancellationToken) ?? throw new ResourceNotFoundException("Customer not found.");
        return await customerPricing.IsCustomerInShopAsync(customerId, context.ShopId, cancellationToken)
            ? customer
            : throw new BusinessRuleViolationException("The customer is not linked to this shop. Add the customer to this shop first.", "customer_not_in_shop");
    }

    public async Task<ProductSku> ActiveSkuAsync(Guid productSkuId, Dictionary<string, string[]> errors, CancellationToken cancellationToken)
    {
        var sku = (await pricing.GetSkusAsync([productSkuId], cancellationToken)).SingleOrDefault();
        if (sku is null)
        {
            Error(errors, "ProductSkuId", "Select a valid SKU.");
            ThrowIfAny(errors);
        }

        if (!sku!.IsActive)
        {
            Error(errors, "ProductSkuId", "The SKU is inactive.");
        }

        return sku;
    }

    /// <summary>Quantity range rules: each bound positive (whole for SKUs sold in whole units), max ≥ min.</summary>
    public static void ValidateQuantities(decimal? min, decimal? max, ProductSku sku, Dictionary<string, string[]> errors)
    {
        if (PricingRules.MinQuantityProblem(min, sku) is { } minProblem)
        {
            Error(errors, "MinQuantity", minProblem);
        }

        if (PricingRules.MinQuantityProblem(max, sku) is { } maxProblem)
        {
            Error(errors, "MaxQuantity", maxProblem);
        }
        else if (max is decimal m && min is decimal n && m < n)
        {
            Error(errors, "MaxQuantity", "The maximum quantity must not be less than the minimum.");
        }
    }

    /// <summary>Start today or later (only checked when the start is new or changed); end on or after start.</summary>
    public static void ValidateDates(DateOnly from, DateOnly? to, DateOnly today, bool startChanged, Dictionary<string, string[]> errors)
    {
        if (startChanged && from < today)
        {
            Error(errors, "EffectiveFrom", "The start date must be today or later.");
        }

        if (to is DateOnly end && end < from)
        {
            Error(errors, "EffectiveTo", "The end date must be on or after the start date.");
        }
        else if (to is DateOnly end2 && end2 < today)
        {
            Error(errors, "EffectiveTo", "The end date cannot be in the past; deactivate the rule instead.");
        }
    }

    public static string Reason(string? value, string field)
    {
        var reason = CatalogueText.Clean(value);
        return reason is null || reason.Length > 500
            ? throw new RequestValidationException(field, "Give a reason (at most 500 characters).")
            : reason;
    }

    /// <summary>True if two inclusive date ranges overlap (null end = open).</summary>
    public static bool DatesOverlap(DateOnly aFrom, DateOnly? aTo, DateOnly bFrom, DateOnly? bTo) =>
        (aTo is null || bFrom <= aTo) && (bTo is null || aFrom <= bTo);

    /// <summary>True if two inclusive quantity ranges overlap (null min = 0, null max = unbounded).</summary>
    public static bool QuantitiesOverlap(decimal? aMin, decimal? aMax, decimal? bMin, decimal? bMax) =>
        (aMax is null || (bMin ?? 0) <= aMax) && (bMax is null || (aMin ?? 0) <= bMax);

    public void Record(string kind, Guid ruleId, string action, string reason, object? previous, object? next, decimal? previousPrice, decimal? newPrice,
        Guid? customerId = null, Guid? customerTypeId = null, Guid? productSkuId = null, Guid? priceListId = null) =>
        customerPricing.Add(new CustomerPricingHistory
        {
            TenantId = context.TenantId,
            ShopId = context.ShopId,
            RuleKind = kind,
            RuleId = ruleId,
            Action = action,
            CustomerId = customerId,
            CustomerTypeId = customerTypeId,
            ProductSkuId = productSkuId,
            PriceListId = priceListId,
            PreviousPrice = previousPrice,
            NewPrice = newPrice,
            PreviousValues = previous is null ? null : JsonSerializer.Serialize(previous, Json),
            NewValues = next is null ? null : JsonSerializer.Serialize(next, Json),
            Reason = reason,
            ChangedByUserId = context.UserId,
        });
}
