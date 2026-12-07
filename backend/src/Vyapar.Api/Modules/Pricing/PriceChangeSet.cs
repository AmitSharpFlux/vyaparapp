using Vyapar.Application.Pricing;
using Vyapar.Domain.Entities.Pricing;

namespace Vyapar.Api.Modules.Pricing;

/// <summary>
/// Applies price changes to one (locked) price list and records a history row for every change, in the same
/// unit of work, so a price can never change without its audit record. Prices are never edited retroactively:
/// a change from a date either updates the price row that starts on that date, or ends the current row the day
/// before and adds a new one. Used by manual edits, bulk updates, imports and copies alike.
/// </summary>
public sealed class PriceChangeSet(IPricingRepository pricing, PriceList list, List<PriceListItem> activeItems, Guid? userId, string source, string reason, Guid? operationId)
{
    public int ChangeCount { get; private set; }

    /// <summary>Groups this operation's history rows (bulk update, import, copy).</summary>
    public Guid? OperationId => operationId;

    /// <summary>The active price of the SKU in effect on the date, if any.</summary>
    public PriceListItem? Current(Guid skuId, DateOnly date) =>
        activeItems.FirstOrDefault(i => i.ProductSkuId == skuId && i.IsEffectiveOn(date));

    /// <summary>Sets the price from <paramref name="from"/>. Returns false when nothing changes.</summary>
    public bool Set(Guid skuId, decimal price, decimal? minQuantity, DateOnly from)
    {
        var now = DateTimeOffset.UtcNow;
        var current = Current(skuId, from);
        if (current is not null && current.SellingPrice == price && current.MinSellingQuantity == minQuantity)
        {
            return false;
        }

        var previousPrice = current?.SellingPrice;
        var previousMin = current?.MinSellingQuantity;
        PriceListItem target;
        if (current is not null && current.EffectiveFrom == from)
        {
            current.SellingPrice = price;
            current.MinSellingQuantity = minQuantity;
            current.UpdatedAt = now;
            target = current;
        }
        else
        {
            DateOnly? end;
            if (current is not null)
            {
                end = current.EffectiveTo;
                current.EffectiveTo = from.AddDays(-1);
                current.UpdatedAt = now;
            }
            else
            {
                var next = activeItems.Where(i => i.ProductSkuId == skuId && i.IsActive && i.EffectiveFrom > from).OrderBy(i => i.EffectiveFrom).FirstOrDefault();
                end = next?.EffectiveFrom.AddDays(-1) ?? list.EffectiveTo;
            }

            target = new PriceListItem
            {
                TenantId = list.TenantId,
                PriceListId = list.PriceListId,
                ProductSkuId = skuId,
                SellingPrice = price,
                MinSellingQuantity = minQuantity,
                EffectiveFrom = from,
                EffectiveTo = end,
                CreatedByUserId = userId,
            };
            pricing.AddItem(target);
            activeItems.Add(target);
        }

        Record(skuId, target.PriceListItemId, PriceChangeTypes.Set, previousPrice, price, previousMin, minQuantity, from);
        return true;
    }

    /// <summary>Removes the SKU's price from <paramref name="from"/> on (current and scheduled). Returns false if it had none.</summary>
    public bool Remove(Guid skuId, DateOnly from)
    {
        var now = DateTimeOffset.UtcNow;
        var current = Current(skuId, from);
        var later = activeItems.Where(i => i.ProductSkuId == skuId && i.IsActive && i.EffectiveFrom > from).ToList();
        if (current is null && later.Count == 0)
        {
            return false;
        }

        if (current is not null)
        {
            if (current.EffectiveFrom >= from)
            {
                current.IsActive = false;
            }
            else
            {
                current.EffectiveTo = from.AddDays(-1);
            }

            current.UpdatedAt = now;
        }

        foreach (var item in later)
        {
            item.IsActive = false;
            item.UpdatedAt = now;
        }

        var reference = current ?? later.OrderBy(i => i.EffectiveFrom).First();
        Record(skuId, reference.PriceListItemId, PriceChangeTypes.Removed, current?.SellingPrice, null, current?.MinSellingQuantity, null, from);
        return true;
    }

    private void Record(Guid skuId, Guid itemId, string type, decimal? previous, decimal? next, decimal? previousMin, decimal? nextMin, DateOnly from)
    {
        pricing.AddHistory(new SkuPriceHistory
        {
            TenantId = list.TenantId,
            PriceListId = list.PriceListId,
            ProductSkuId = skuId,
            PriceListItemId = itemId,
            ChangeType = type,
            ChangeSource = source,
            PreviousPrice = previous,
            NewPrice = next,
            PreviousMinSellingQuantity = previousMin,
            NewMinSellingQuantity = nextMin,
            EffectiveFrom = from,
            Reason = reason,
            OperationId = operationId,
            ChangedByUserId = userId,
        });
        ChangeCount++;
    }
}
