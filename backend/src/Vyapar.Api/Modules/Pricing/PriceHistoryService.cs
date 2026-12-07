using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Pricing.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Common.Models;
using Vyapar.Application.Pricing;

namespace Vyapar.Api.Modules.Pricing;

/// <summary>Read-only access to the append-only price history of the active shop's price lists.</summary>
public sealed class PriceHistoryService(IPricingRepository pricing, PricingContext context, PermissionGuard guard)
{
    public async Task<PagedResult<PriceHistoryResponse>> SearchAsync(PriceHistoryQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        await guard.RequireAsync(PermissionCodes.PricingHistoryView, cancellationToken);
        if (query.ProductSkuId is null && query.PriceListId is null)
        {
            throw new RequestValidationException(nameof(query.ProductSkuId), "Choose a SKU or a price list.");
        }

        if (query.PriceListId is Guid listId)
        {
            await context.FindListAsync(listId, cancellationToken);
        }

        // Only lists of the active shop are shown; history of other shops' lists stays with those shops.
        var lists = (await pricing.ListPriceListsAsync(context.ShopId, cancellationToken)).ToDictionary(x => x.PriceListId);
        var listIds = query.PriceListId is Guid selected ? [selected] : lists.Keys.ToList();
        var (page, total) = await pricing.SearchHistoryAsync(query.ProductSkuId, listIds, query.Page, query.PageSize, cancellationToken);
        var skus = (await pricing.GetSkusAsync(page.Select(r => r.ProductSkuId).Distinct().ToList(), cancellationToken)).ToDictionary(s => s.ProductSkuId);
        var users = await pricing.GetMemberNamesAsync(page.Where(r => r.ChangedByUserId is not null).Select(r => r.ChangedByUserId!.Value).Distinct().ToList(), cancellationToken);
        var items = page.Select(r =>
        {
            var list = lists[r.PriceListId];
            return new PriceHistoryResponse(
                r.SkuPriceHistoryId, r.PriceListId, list.PriceListCode, list.PriceListName, list.CurrencyCode,
                r.ProductSkuId, skus.TryGetValue(r.ProductSkuId, out var sku) ? sku.SkuCode : string.Empty,
                r.ChangeType, r.ChangeSource, r.PreviousPrice, r.NewPrice, r.PreviousMinSellingQuantity, r.NewMinSellingQuantity,
                r.EffectiveFrom, r.Reason, r.OperationId, r.ChangedByUserId,
                r.ChangedByUserId is Guid u ? users.GetValueOrDefault(u) : null, r.ChangedAt);
        }).ToList();
        return new PagedResult<PriceHistoryResponse>(items, query.Page, query.PageSize, total);
    }
}
