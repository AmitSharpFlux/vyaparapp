using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Application.Pricing;
using Vyapar.Domain.Entities.Pricing;

namespace Vyapar.Api.Modules.Pricing;

/// <summary>
/// The active shop for pricing: its currency and its calendar ("today" in the shop's time zone). Price lists of
/// other shops, even in the same business, are treated as not found.
/// </summary>
public sealed class PricingContext(IPricingRepository pricing, ITenantContext tenant, TimeProvider clock)
{
    private ShopPricingSettings? settings;

    public Guid ShopId => tenant.CurrentShopId ?? throw new InvalidOperationException("Shop context required.");
    public Guid? UserId => tenant.CurrentUserId;
    public Guid TenantId => tenant.CurrentTenantId ?? throw new InvalidOperationException("Tenant context required.");

    public async Task<ShopPricingSettings> SettingsAsync(CancellationToken cancellationToken) =>
        settings ??= await pricing.GetShopSettingsAsync(ShopId, cancellationToken) ?? throw new ResourceNotFoundException("Shop not found.");

    public async Task<DateOnly> TodayAsync(CancellationToken cancellationToken) =>
        Today((await SettingsAsync(cancellationToken)).TimeZone, clock.GetUtcNow());

    /// <summary>The calendar date at <paramref name="now"/> in the time zone (UTC if unknown).</summary>
    public static DateOnly Today(string? timeZone, DateTimeOffset now)
    {
        TimeZoneInfo zone;
        try
        {
            zone = string.IsNullOrWhiteSpace(timeZone) ? TimeZoneInfo.Utc : TimeZoneInfo.FindSystemTimeZoneById(timeZone);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            zone = TimeZoneInfo.Utc;
        }

        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
    }

    /// <summary>A price list of the active shop (tracked), or 404.</summary>
    public async Task<PriceList> FindListAsync(Guid priceListId, CancellationToken cancellationToken)
    {
        var list = await pricing.GetPriceListAsync(priceListId, cancellationToken);
        return list is null || list.ShopId != ShopId ? throw new ResourceNotFoundException("Price list not found.") : list;
    }
}
