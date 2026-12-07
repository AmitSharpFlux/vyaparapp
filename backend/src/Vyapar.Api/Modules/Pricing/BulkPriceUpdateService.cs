using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Pricing.DTOs;
using Vyapar.Api.Modules.Products;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Pricing;
using Vyapar.Domain.Entities.Pricing;
using Vyapar.Domain.Entities.Products;
using static Vyapar.Api.Modules.Products.ProductCategoryService;

namespace Vyapar.Api.Modules.Pricing;

/// <summary>
/// Bulk price changes in two steps. <see cref="PreviewAsync"/> lists every affected SKU with old and new prices
/// and returns a token over exactly those changes; <see cref="ApplyAsync"/> recomputes them under a lock and only
/// saves if they still match the token, so what the user confirmed is what gets saved. Every changed SKU gets a
/// history row; a change that would make any price zero or negative rejects the whole operation.
/// </summary>
public sealed class BulkPriceUpdateService(IPricingRepository pricing, PricingContext context, ProductCategoryService categories, PermissionGuard guard)
{
    public const int MaxAffectedSkus = 5000;

    public async Task<BulkPricePreviewResponse> PreviewAsync(Guid priceListId, BulkPriceUpdateRequest request, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.PricingBulkUpdate, cancellationToken);
        var list = await context.FindListAsync(priceListId, cancellationToken);
        var plan = await PlanAsync(list, request, cancellationToken);
        return plan.Preview;
    }

    public async Task<BulkPriceApplyResponse> ApplyAsync(Guid priceListId, BulkPriceUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.PricingBulkUpdate, cancellationToken);
        var list = await context.FindListAsync(priceListId, cancellationToken);
        if (string.IsNullOrWhiteSpace(request.PreviewToken))
        {
            throw new RequestValidationException(nameof(request.PreviewToken), "Preview the changes and confirm them before applying.");
        }

        await pricing.LockPriceListAsync(priceListId, cancellationToken);
        var plan = await PlanAsync(list, request, cancellationToken);
        if (plan.Preview.Errors.Count > 0)
        {
            throw new BusinessRuleViolationException("Some new prices are not valid. Review the preview.", "invalid_prices", plan.Preview.Errors);
        }

        if (!string.Equals(plan.Preview.PreviewToken, request.PreviewToken, StringComparison.Ordinal))
        {
            throw new BusinessRuleViolationException("Prices changed since the preview. Preview again and confirm the new list.", "preview_outdated");
        }

        if (plan.Preview.ChangeCount == 0)
        {
            throw new BusinessRuleViolationException("There is nothing to change.", "no_changes");
        }

        var operationId = Guid.CreateVersion7();
        var changes = new PriceChangeSet(pricing, list, plan.Items, context.UserId, PriceChangeSources.Bulk, CatalogueText.Clean(request.Reason)!, operationId);
        foreach (var change in plan.Preview.Changes)
        {
            changes.Set(change.Sku.ProductSkuId, change.NewPrice, change.NewMinSellingQuantity, plan.Preview.EffectiveFrom);
        }

        await pricing.SaveChangesAsync(cancellationToken);
        return new BulkPriceApplyResponse(operationId, changes.ChangeCount, plan.Preview.EffectiveFrom);
    }

    /// <summary>A token identifying an exact set of changes; equal plans give equal tokens.</summary>
    public static string Token(Guid priceListId, DateOnly from, IEnumerable<BulkPriceChange> changes)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"{priceListId:N}|{from:yyyy-MM-dd}");
        foreach (var c in changes.OrderBy(c => c.Sku.ProductSkuId))
        {
            text.Append(CultureInfo.InvariantCulture, $"|{c.Sku.ProductSkuId:N}:{c.OldPrice}:{c.NewPrice}:{c.OldMinSellingQuantity}:{c.NewMinSellingQuantity}");
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    internal static BulkPriceChange Change(ProductSku sku, PriceListItem? current, decimal newPrice, decimal? newMin)
    {
        var old = current?.SellingPrice;
        return new BulkPriceChange(
            PricingRules.Summary(sku), old, newPrice,
            old is decimal o ? newPrice - o : null,
            old is decimal p && p != 0 ? decimal.Round((newPrice - p) / p * 100m, 2) : null,
            current?.MinSellingQuantity, newMin);
    }

    private sealed record Plan(BulkPricePreviewResponse Preview, List<PriceListItem> Items);

    private async Task<Plan> PlanAsync(PriceList list, BulkPriceUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var today = await context.TodayAsync(cancellationToken);
        var mode = request.Mode?.Trim().ToLowerInvariant() ?? string.Empty;
        var from = request.EffectiveFrom ?? PricingRules.DefaultEffectiveFrom(today, list);
        var step = request.RoundTo ?? 0.01m;
        var errors = new Dictionary<string, string[]>();
        if (!BulkPriceModes.All.Contains(mode))
        {
            Error(errors, nameof(request.Mode), "Use percentage, fixed_amount or set.");
        }

        if (CatalogueText.Clean(request.Reason) is null)
        {
            Error(errors, nameof(request.Reason), "Give a reason for the change.");
        }

        if (!PricingRules.RoundingSteps.Contains(step))
        {
            Error(errors, nameof(request.RoundTo), "Use 0.01, 0.05, 0.10, 0.50, 1, 5 or 10.");
        }

        if (PricingRules.DateProblem(from, today, list) is { } dateProblem)
        {
            Error(errors, nameof(request.EffectiveFrom), dateProblem);
        }

        if (mode is BulkPriceModes.Percentage or BulkPriceModes.FixedAmount)
        {
            if (request.Value is not decimal value || value == 0)
            {
                Error(errors, nameof(request.Value), "Enter a non-zero change.");
            }
            else if (mode == BulkPriceModes.Percentage && (value <= -100 || value > 1000))
            {
                Error(errors, nameof(request.Value), "Use a percentage above -100 and up to 1000.");
            }
            else if (decimal.Round(value, 2) != value)
            {
                Error(errors, nameof(request.Value), "Use at most 2 decimal places.");
            }
        }
        else if (mode == BulkPriceModes.SetPrices && (request.Items is null || request.Items.Count == 0))
        {
            Error(errors, nameof(request.Items), "List the SKUs and their new prices.");
        }

        ThrowIfAny(errors);
        var problems = new List<BulkPriceError>();
        var changes = new List<BulkPriceChange>();
        var unchanged = 0;
        var skipped = 0;
        List<PriceListItem> items;
        if (mode == BulkPriceModes.SetPrices)
        {
            var requested = request.Items!;
            if (requested.Count > MaxAffectedSkus)
            {
                throw new RequestValidationException(nameof(request.Items), $"Send at most {MaxAffectedSkus} prices at once.");
            }

            if (requested.GroupBy(i => i.ProductSkuId).Any(g => g.Count() > 1))
            {
                throw new RequestValidationException(nameof(request.Items), "Each SKU can appear only once.");
            }

            var ids = requested.Select(i => i.ProductSkuId).ToList();
            var skus = (await pricing.GetSkusAsync(ids, cancellationToken)).ToDictionary(s => s.ProductSkuId);
            items = await pricing.ListActiveItemsAsync(list.PriceListId, ids, cancellationToken);
            foreach (var item in requested)
            {
                if (!skus.TryGetValue(item.ProductSkuId, out var sku))
                {
                    problems.Add(new BulkPriceError(item.ProductSkuId, null, "Unknown SKU."));
                    continue;
                }

                var problem = PricingRules.PriceProblem(item.SellingPrice) ?? PricingRules.MinQuantityProblem(item.MinSellingQuantity, sku)
                    ?? (!sku.IsActive ? "The SKU is inactive." : null);
                if (problem is not null)
                {
                    problems.Add(new BulkPriceError(sku.ProductSkuId, sku.SkuCode, problem));
                    continue;
                }

                var current = Current(items, sku.ProductSkuId, from);
                if (current is not null && current.SellingPrice == item.SellingPrice && current.MinSellingQuantity == item.MinSellingQuantity)
                {
                    unchanged++;
                    continue;
                }

                changes.Add(Change(sku, current, item.SellingPrice, item.MinSellingQuantity));
            }
        }
        else
        {
            List<Guid>? scopeIds = null;
            if (request.ProductSkuIds is { Count: > 0 } chosen || request.CategoryId is not null || request.ProductId is not null)
            {
                IReadOnlyCollection<Guid>? categoryIds = null;
                if (request.CategoryId is Guid categoryId)
                {
                    var index = await categories.LoadIndexAsync(cancellationToken);
                    categoryIds = index.Find(categoryId) is null
                        ? throw new RequestValidationException(nameof(request.CategoryId), "Select a valid category.")
                        : index.SubtreeIds(categoryId);
                }

                scopeIds = await pricing.ListSkuIdsAsync(new SkuScope(categoryIds, request.ProductId, request.ProductSkuIds is { Count: > 0 } ? request.ProductSkuIds : null), cancellationToken);
            }

            items = await pricing.ListActiveItemsAsync(list.PriceListId, scopeIds, cancellationToken);
            var priced = items.Where(i => i.IsEffectiveOn(from)).ToList();
            skipped = scopeIds is null ? 0 : scopeIds.Count - priced.Select(i => i.ProductSkuId).Distinct().Count();
            if (priced.Count > MaxAffectedSkus)
            {
                throw new BusinessRuleViolationException($"This change affects more than {MaxAffectedSkus} SKUs. Narrow the selection.", "too_many_skus");
            }

            var skus = (await pricing.GetSkusAsync(priced.Select(i => i.ProductSkuId).ToList(), cancellationToken)).ToDictionary(s => s.ProductSkuId);
            foreach (var current in priced)
            {
                var sku = skus[current.ProductSkuId];
                var newPrice = PricingRules.Adjust(current.SellingPrice, mode, request.Value!.Value, step);
                if (PricingRules.PriceProblem(newPrice) is { } problem)
                {
                    problems.Add(new BulkPriceError(sku.ProductSkuId, sku.SkuCode, $"{current.SellingPrice:0.00} would become {newPrice:0.00}: {problem}"));
                    continue;
                }

                if (newPrice == current.SellingPrice)
                {
                    unchanged++;
                    continue;
                }

                changes.Add(Change(sku, current, newPrice, current.MinSellingQuantity));
            }
        }

        changes = changes.OrderBy(c => c.Sku.ProductName, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Sku.VariantName, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Sku.SkuCode, StringComparer.Ordinal).ToList();
        var preview = new BulkPricePreviewResponse(list.PriceListId, list.CurrencyCode, from, changes.Count, unchanged, Math.Max(skipped, 0), changes, problems, Token(list.PriceListId, from, changes));
        return new Plan(preview, items);
    }

    private static PriceListItem? Current(List<PriceListItem> items, Guid skuId, DateOnly date) =>
        items.FirstOrDefault(i => i.ProductSkuId == skuId && i.IsEffectiveOn(date));
}
