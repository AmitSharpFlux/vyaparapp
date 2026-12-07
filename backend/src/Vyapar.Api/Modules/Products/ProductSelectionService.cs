using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Vyapar.Api.Configuration;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Products.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Products;

namespace Vyapar.Api.Modules.Products;

/// <summary>
/// Finds the SKUs a request like "rice" or "basmati 5kg" could mean. It never picks for the user: only an exact SKU
/// code or barcode is auto-selected; any name-based match, even a single one, must be confirmed, and several
/// matches are returned grouped by product and variant for the user to choose from. Reused by order entry.
/// </summary>
public sealed partial class ProductSelectionService(IProductSkuRepository skus, PermissionGuard guard, IOptions<ProductCatalogueOptions> options)
{
    private const int MaxTokens = 6;

    public async Task<SkuMatchResponse> MatchAsync(string? query, bool includeInactive, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ProductSkusView, cancellationToken);
        var text = CatalogueText.Clean(query);
        if (text is null || text.Length > 100)
        {
            throw new RequestValidationException("query", "Enter 1–100 characters to search for.");
        }

        var exact = await skus.FindExactAsync(text, includeInactive, cancellationToken);
        if (exact.Count == 1)
        {
            var sku = ProductSkuService.Map(exact[0]);
            return new SkuMatchResponse(text, SkuMatchStatuses.Exact, false, sku.ProductSkuId, 1, false, $"{sku.DisplayName} ({sku.SkuCode}).", Group([sku]));
        }

        var limit = options.Value.MaxSkuMatches;
        var matches = await skus.MatchAsync(Tokens(text), includeInactive, limit + 1, cancellationToken);
        var truncated = matches.Count > limit;
        var mapped = matches.Take(limit).Select(ProductSkuService.Map).ToList();
        var (status, message) = mapped.Count switch
        {
            0 => (SkuMatchStatuses.None, $"No product matches \"{text}\"."),
            1 => (SkuMatchStatuses.SingleMatch, $"One item matches \"{text}\": {mapped[0].DisplayName}. Confirm it is the right one."),
            _ => (SkuMatchStatuses.Ambiguous, $"{(truncated ? $"More than {limit}" : mapped.Count.ToString(System.Globalization.CultureInfo.InvariantCulture))} items match \"{text}\". Choose the exact item."),
        };
        return new SkuMatchResponse(text, status, mapped.Count > 0, null, mapped.Count, truncated, message, Group(mapped));
    }

    /// <summary>Lower-case words, with numbers split from units so "5kg" also matches "5 kg bag".</summary>
    public static IReadOnlyList<string> Tokens(string text) =>
        NumberUnitBoundary().Replace(text.ToLowerInvariant(), " ")
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .Take(MaxTokens)
            .ToList();

    private static List<SkuMatchProductGroup> Group(IReadOnlyList<ProductSkuResponse> matches) =>
        matches
            .GroupBy(s => s.Product.ProductId)
            .Select(p => new SkuMatchProductGroup(
                p.First().Product,
                p.GroupBy(s => s.Variant?.ProductVariantId)
                    .Select(v => new SkuMatchVariantGroup(v.First().Variant, v.ToList()))
                    .ToList()))
            .ToList();

    [GeneratedRegex(@"(?<=\d)(?=[a-z])|(?<=[a-z])(?=\d)")]
    private static partial Regex NumberUnitBoundary();
}
