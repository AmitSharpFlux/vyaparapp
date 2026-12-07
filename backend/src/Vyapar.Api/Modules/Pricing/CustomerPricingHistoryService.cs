using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Pricing.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Common.Models;
using Vyapar.Application.Pricing;

namespace Vyapar.Api.Modules.Pricing;

/// <summary>Read-only, append-only history of customer, customer-type and assignment pricing in the active shop.</summary>
public sealed class CustomerPricingHistoryService(ICustomerPricingRepository customerPricing, IPricingRepository pricing, PricingContext context, PermissionGuard guard)
{
    public async Task<PagedResult<CustomerPricingHistoryResponse>> SearchAsync(CustomerPricingHistoryQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        await guard.RequireAsync(PermissionCodes.CustomerPricingHistoryView, cancellationToken);
        if (query.CustomerId is null && query.CustomerTypeId is null && query.ProductSkuId is null)
        {
            throw new RequestValidationException(nameof(query.CustomerId), "Choose a customer, customer type or SKU.");
        }

        var (rows, total) = await customerPricing.SearchHistoryAsync(context.ShopId, query.CustomerId, query.CustomerTypeId, query.ProductSkuId, query.Page, query.PageSize, cancellationToken);
        var skus = (await pricing.GetSkusAsync(rows.Where(r => r.ProductSkuId is not null).Select(r => r.ProductSkuId!.Value).Distinct().ToList(), cancellationToken)).ToDictionary(s => s.ProductSkuId);
        var users = await pricing.GetMemberNamesAsync(rows.Where(r => r.ChangedByUserId is not null).Select(r => r.ChangedByUserId!.Value).Distinct().ToList(), cancellationToken);
        var items = rows.Select(r => new CustomerPricingHistoryResponse(
            r.CustomerPricingHistoryId, r.RuleKind, r.RuleId, r.Action, r.CustomerId, r.CustomerTypeId, r.ProductSkuId,
            r.ProductSkuId is Guid s && skus.TryGetValue(s, out var sku) ? sku.SkuCode : null,
            r.PriceListId, r.PreviousPrice, r.NewPrice, r.PreviousValues, r.NewValues, r.Reason, r.ChangedByUserId,
            r.ChangedByUserId is Guid u ? users.GetValueOrDefault(u) : null, r.ChangedAt)).ToList();
        return new PagedResult<CustomerPricingHistoryResponse>(items, query.Page, query.PageSize, total);
    }
}
