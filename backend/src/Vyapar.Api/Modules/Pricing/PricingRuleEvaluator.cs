using System.Globalization;
using Vyapar.Domain.Entities.Pricing;

namespace Vyapar.Api.Modules.Pricing;

/// <summary>A price-list price that could serve as the base (standard) price.</summary>
public sealed record ListPrice(
    string Source,
    Guid PriceListId,
    string PriceListCode,
    string PriceListName,
    Guid PriceListItemId,
    decimal Price,
    string CurrencyCode,
    decimal? MinQuantity,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo);

/// <summary>A one-time price for the current transaction only; never stored as a rule or price.</summary>
public sealed record PricingOverrideInput(decimal Price, string Reason, Guid? UserId, DateTimeOffset AppliedAt);

/// <summary>Everything the evaluator needs for one SKU line, loaded beforehand (no database access inside).</summary>
/// <param name="CustomerRules">Active customer-specific rules of the customer for the SKU in effect on the date.</param>
/// <param name="TypeRules">Active customer-type rules of the customer's type for the SKU in effect on the date.</param>
/// <param name="AssignedListPrice">Price from the customer's assigned list, if it has one in effect for the SKU.</param>
/// <param name="BaseListPrice">Price from the selected or the shop's default list, if any.</param>
/// <param name="BaseMissingStatus">Status to report when no price at all applies (no list, missing price…).</param>
/// <param name="Quantity">Selling units; null when unknown (price-list lookup only: minimums are reported, not enforced).</param>
public sealed record PricingInputs(
    decimal? Quantity,
    string ShopCurrency,
    IReadOnlyList<CustomerSkuPrice> CustomerRules,
    IReadOnlyList<CustomerTypeSkuPrice> TypeRules,
    ListPrice? AssignedListPrice,
    IReadOnlyList<string> Notes,
    ListPrice? BaseListPrice,
    string BaseMissingStatus,
    string BaseMissingMessage,
    PricingOverrideInput? Override);

public sealed record AppliedPricingRule(
    string RuleKind,
    Guid RuleId,
    string Description,
    string? RuleType,
    decimal? DiscountPercent,
    decimal? DiscountAmount,
    decimal? MinQuantity,
    decimal? MaxQuantity,
    int? Priority,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo);

public sealed record PricingConflict(string RuleKind, Guid RuleId, string Description, decimal? Price, decimal? MinQuantity, decimal? MaxQuantity, int? Priority);

public sealed record OverrideAudit(decimal? OriginalPrice, decimal OverridePrice, string Reason, Guid? UserId, DateTimeOffset AppliedAt);

public static class PriceDecisionStatuses
{
    public const string Priced = "priced";

    /// <summary>Two or more rules at the same priority level apply; they must be corrected, none is picked.</summary>
    public const string Conflict = "conflict";

    /// <summary>A discount rule applies but would give zero or less, or cannot be applied to the base price.</summary>
    public const string InvalidRule = "invalid_rule";
}

/// <param name="StandardPrice">The price-list price the customer would otherwise pay (assigned or default list).</param>
/// <param name="OriginalPrice">With an override: the price that would have applied without it.</param>
public sealed record PriceDecision(
    string Status,
    decimal? SellingPrice,
    string? CurrencyCode,
    string? PricingSource,
    AppliedPricingRule? Rule,
    ListPrice? StandardPrice,
    ListPrice? PriceListUsed,
    IReadOnlyList<PricingConflict> Conflicts,
    OverrideAudit? Override,
    IReadOnlyList<string> Explanation,
    string Message);

/// <summary>
/// The single pricing decision procedure. Priority, highest first:
/// 1. one-time transaction override, 2. customer-specific price, 3. customer-type rule (lowest priority number),
/// 4. the customer's assigned price list, 5. the selected or shop default price list.
/// Rules apply only when the quantity is within their range (inclusive). Two applicable rules at the same level
/// are a conflict: no price is chosen. Pure and deterministic: equal inputs give equal decisions.
/// </summary>
public static class PricingRuleEvaluator
{
    public static PriceDecision Evaluate(PricingInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var explanation = new List<string>(inputs.Notes);
        var standard = Standard(inputs, explanation);
        var decision = EvaluateRules(inputs, standard, explanation);
        if (inputs.Override is not { } over)
        {
            return decision;
        }

        // The override replaces the price for this transaction only; everything else stays as resolved.
        var currency = decision.CurrencyCode ?? standard?.CurrencyCode ?? inputs.ShopCurrency;
        explanation.Add($"One-time override to {Money(over.Price, currency)} (reason: {over.Reason}); stored prices and rules are unchanged.");
        return decision with
        {
            Status = PriceDecisionStatuses.Priced,
            SellingPrice = over.Price,
            CurrencyCode = currency,
            PricingSource = PricingSourceCodes.TransactionOverride,
            Override = new OverrideAudit(decision.Status == PriceDecisionStatuses.Priced ? decision.SellingPrice : null, over.Price, over.Reason, over.UserId, over.AppliedAt),
            Explanation = explanation,
            Message = $"Override {Money(over.Price, currency)} for this transaction only.",
        };
    }

    /// <summary>Inclusive range check; without a quantity only unconditional rules apply.</summary>
    public static bool InRange(decimal? quantity, decimal? min, decimal? max) =>
        quantity is decimal q ? q >= (min ?? 0) && (max is null || q <= max) : min is null && max is null;

    private static PriceDecision EvaluateRules(PricingInputs inputs, ListPrice? standard, List<string> explanation)
    {
        var quantity = inputs.Quantity;

        // 2. Customer-specific price.
        var customer = inputs.CustomerRules.Where(r => InRange(quantity, r.MinQuantity, r.MaxQuantity)).OrderBy(r => r.CustomerSkuPriceId).ToList();
        if (inputs.CustomerRules.Count > 0 && customer.Count == 0)
        {
            explanation.Add(quantity is decimal q ? $"Customer-specific prices exist but none covers quantity {Qty(q)}." : "Customer-specific prices exist but depend on the quantity.");
        }

        if (customer.Count > 1)
        {
            return Conflict(customer.Select(r => new PricingConflict(CustomerPricingRuleKinds.CustomerSkuPrice, r.CustomerSkuPriceId, r.Reason, r.SellingPrice, r.MinQuantity, r.MaxQuantity, null)).ToList(),
                "customer-specific prices", standard, explanation);
        }

        if (customer.Count == 1)
        {
            var rule = customer[0];
            explanation.Add($"Customer-specific price {Money(rule.SellingPrice, rule.CurrencyCode)} applies ({rule.Reason}).");
            return Priced(rule.SellingPrice, rule.CurrencyCode, PricingSourceCodes.CustomerSpecific,
                new AppliedPricingRule(CustomerPricingRuleKinds.CustomerSkuPrice, rule.CustomerSkuPriceId, rule.Reason, null, null, null, rule.MinQuantity, rule.MaxQuantity, null, rule.EffectiveFrom, rule.EffectiveTo),
                standard, null, explanation);
        }

        // 3. Customer-type rule: the strongest (lowest) priority among rules covering the quantity.
        var typeRules = inputs.TypeRules.Where(r => InRange(quantity, r.MinQuantity, r.MaxQuantity)).ToList();
        if (typeRules.Count > 0)
        {
            var top = typeRules.Min(r => r.Priority);
            var winners = typeRules.Where(r => r.Priority == top).OrderBy(r => r.CustomerTypeSkuPriceId).ToList();
            if (winners.Count > 1)
            {
                return Conflict(winners.Select(r => new PricingConflict(CustomerPricingRuleKinds.CustomerTypePrice, r.CustomerTypeSkuPriceId, r.Description, r.FixedPrice, r.MinQuantity, r.MaxQuantity, r.Priority)).ToList(),
                    $"customer-type rules with priority {top}", standard, explanation);
            }

            var rule = winners[0];
            if (typeRules.Count > 1)
            {
                explanation.Add($"{typeRules.Count} customer-type rules cover this quantity; priority {top} is the strongest.");
            }

            var applied = new AppliedPricingRule(CustomerPricingRuleKinds.CustomerTypePrice, rule.CustomerTypeSkuPriceId, rule.Description, rule.RuleType,
                rule.DiscountPercent, rule.DiscountAmount, rule.MinQuantity, rule.MaxQuantity, rule.Priority, rule.EffectiveFrom, rule.EffectiveTo);
            if (rule.RuleType == CustomerTypeRuleTypes.FixedPrice)
            {
                explanation.Add($"Customer-type price {Money(rule.FixedPrice!.Value, rule.CurrencyCode)} applies ({rule.Description}).");
                return Priced(rule.FixedPrice.Value, rule.CurrencyCode, PricingSourceCodes.CustomerType, applied, standard, null, explanation);
            }

            if (standard is null)
            {
                explanation.Add("A customer-type discount applies, but there is no base price to discount.");
                return new PriceDecision(inputs.BaseMissingStatus, null, null, null, applied, null, null, [], null, explanation,
                    $"The customer-type discount needs a base price. {inputs.BaseMissingMessage}");
            }

            if (rule.RuleType == CustomerTypeRuleTypes.AmountDiscount && rule.CurrencyCode != standard.CurrencyCode)
            {
                explanation.Add($"The discount is in {rule.CurrencyCode} but the base price is in {standard.CurrencyCode}.");
                return Invalid(applied, standard, explanation, "The customer-type discount's currency does not match the base price.");
            }

            var price = rule.RuleType == CustomerTypeRuleTypes.PercentageDiscount
                ? decimal.Round(standard.Price * (1 - (rule.DiscountPercent!.Value / 100m)), 2, MidpointRounding.AwayFromZero)
                : standard.Price - rule.DiscountAmount!.Value;
            if (price <= 0)
            {
                explanation.Add($"The discount would make the price {Money(price, standard.CurrencyCode)}.");
                return Invalid(applied, standard, explanation, "The customer-type discount would make the price zero or negative.");
            }

            var what = rule.RuleType == CustomerTypeRuleTypes.PercentageDiscount
                ? $"{rule.DiscountPercent!.Value.ToString("0.##", CultureInfo.InvariantCulture)}% off"
                : $"{Money(rule.DiscountAmount!.Value, rule.CurrencyCode)} off";
            explanation.Add($"Customer-type discount {what} {Money(standard.Price, standard.CurrencyCode)} ({rule.Description}).");
            return Priced(price, standard.CurrencyCode, PricingSourceCodes.CustomerType, applied, standard, standard, explanation);
        }

        // 4./5. Price lists: the customer's assigned list, then the selected or default list.
        if (standard is not null)
        {
            explanation.Add($"Price list {standard.PriceListName} ({standard.PriceListCode}) gives {Money(standard.Price, standard.CurrencyCode)}.");
            return Priced(standard.Price, standard.CurrencyCode, standard.Source, null, standard, standard, explanation);
        }

        return new PriceDecision(inputs.BaseMissingStatus, null, null, null, null, null, null, [], null, explanation, inputs.BaseMissingMessage);
    }

    /// <summary>The applicable list price: assigned list first, then selected/default; lists whose minimum quantity is not met are skipped.</summary>
    private static ListPrice? Standard(PricingInputs inputs, List<string> explanation)
    {
        foreach (var candidate in new[] { inputs.AssignedListPrice, inputs.BaseListPrice })
        {
            if (candidate is null)
            {
                continue;
            }

            if (candidate.MinQuantity is decimal min && inputs.Quantity is decimal q && q < min)
            {
                explanation.Add($"{candidate.PriceListName} price needs at least {Qty(min)}; skipped for quantity {Qty(q)}.");
                continue;
            }

            return candidate;
        }

        return null;
    }

    private static PriceDecision Priced(decimal price, string currency, string source, AppliedPricingRule? rule, ListPrice? standard, ListPrice? listUsed, List<string> explanation) =>
        new(PriceDecisionStatuses.Priced, price, currency, source, rule, standard, listUsed, [], null, explanation, $"{Money(price, currency)} ({source}).");

    private static PriceDecision Conflict(List<PricingConflict> conflicts, string level, ListPrice? standard, List<string> explanation)
    {
        explanation.Add($"{conflicts.Count} {level} apply to the same quantity; none is chosen.");
        return new PriceDecision(PriceDecisionStatuses.Conflict, null, null, null, null, standard, null, conflicts, null, explanation,
            $"Conflicting {level}. Correct the rules so only one applies.");
    }

    private static PriceDecision Invalid(AppliedPricingRule rule, ListPrice standard, List<string> explanation, string message) =>
        new(PriceDecisionStatuses.InvalidRule, null, null, null, rule, standard, null, [], null, explanation, message);

    private static string Money(decimal amount, string currency) => $"{currency} {amount.ToString("0.00", CultureInfo.InvariantCulture)}";

    private static string Qty(decimal quantity) => quantity.ToString("0.####", CultureInfo.InvariantCulture);
}
