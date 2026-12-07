using Vyapar.Api.Modules.Pricing;
using Vyapar.Api.Modules.Pricing.DTOs;
using Vyapar.Application.Pricing;
using Vyapar.Domain.Entities.Pricing;
using Vyapar.Domain.Entities.Products;

namespace Vyapar.Infrastructure.IntegrationTests;

/// <summary>Price arithmetic and the price-change algorithm, without a database.</summary>
public sealed class PricingRuleTests
{
    private static readonly DateOnly Day = new(2026, 12, 5);

    [Theory]
    [InlineData("percentage", 120, 5, 0.01, 126)]
    [InlineData("percentage", 575, 5, 0.01, 603.75)]
    [InlineData("percentage", 99.99, 10, 0.01, 109.99)]   // 109.989 rounds half away from zero
    [InlineData("percentage", 126, 5, 1, 132)]
    [InlineData("percentage", 64, -10, 0.5, 57.5)]       // 57.6 → nearest 0.50
    [InlineData("fixed_amount", 60, -2, 0.01, 58)]
    [InlineData("fixed_amount", 1.5, -2, 0.01, -0.5)]    // flagged as invalid by PriceProblem
    public void AdjustmentsUseDecimalArithmeticAndRounding(string mode, double price, double value, double step, double expected) =>
        Assert.Equal((decimal)expected, PricingRules.Adjust((decimal)price, mode, (decimal)value, (decimal)step));

    [Theory]
    [InlineData(120, null)]
    [InlineData(0.01, null)]
    [InlineData(0, "greater than zero")]
    [InlineData(-5, "greater than zero")]
    [InlineData(10.555, "2 decimal places")]
    public void PricesArePositiveWithTwoDecimals(double price, string? problem)
    {
        var actual = PricingRules.PriceProblem((decimal)price);
        if (problem is null)
        {
            Assert.Null(actual);
        }
        else
        {
            Assert.Contains(problem, actual, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ChangesUpdateSameDayRowsAndSplitEarlierOnes()
    {
        var (changes, repo, items, sku) = NewChangeSet();
        Assert.True(changes.Set(sku, 120m, null, Day));
        Assert.False(changes.Set(sku, 120m, null, Day));       // nothing to change, nothing recorded
        Assert.True(changes.Set(sku, 125m, null, Day));        // same start date: updated in place
        Assert.Single(items);
        Assert.Equal(125m, items[0].SellingPrice);

        Assert.True(changes.Set(sku, 130m, null, Day.AddDays(10))); // later date: current row ends the day before
        Assert.Equal(2, items.Count);
        Assert.Equal(Day.AddDays(9), items[0].EffectiveTo);
        Assert.Equal(Day.AddDays(10), items[1].EffectiveFrom);
        Assert.Null(items[1].EffectiveTo);

        Assert.True(changes.Set(sku, 122m, null, Day.AddDays(5)));  // in between: fits before the scheduled price
        var middle = items.Single(i => i.EffectiveFrom == Day.AddDays(5));
        Assert.Equal(Day.AddDays(9), middle.EffectiveTo);
        Assert.Equal(Day.AddDays(4), items.Single(i => i.EffectiveFrom == Day).EffectiveTo);

        Assert.Equal([(null, 120m), (120m, 125m), (125m, 130m), (125m, 122m)], repo.History.Select(h => (h.PreviousPrice, h.NewPrice)));
        Assert.All(repo.History, h => Assert.Equal("test", h.Reason));
    }

    [Fact]
    public void RemovalEndsCurrentPricesAndCancelsScheduledOnes()
    {
        var (changes, repo, items, sku) = NewChangeSet();
        changes.Set(sku, 120m, null, Day);
        changes.Set(sku, 130m, null, Day.AddDays(10));
        Assert.True(changes.Remove(sku, Day.AddDays(3)));
        Assert.Equal(Day.AddDays(2), items[0].EffectiveTo);
        Assert.False(items[1].IsActive);
        Assert.Null(changes.Current(sku, Day.AddDays(3)));
        Assert.Equal(PriceChangeTypes.Removed, repo.History[^1].ChangeType);
        Assert.Null(repo.History[^1].NewPrice);
        Assert.False(changes.Remove(sku, Day.AddDays(20)));
    }

    [Fact]
    public void PreviewTokensChangeWhenPricesChange()
    {
        var summary = new SkuSummary(Guid.NewGuid(), "A", "Rice", null, "1 kg packet", "pkt", true);
        var list = Guid.NewGuid();
        BulkPriceChange Change(decimal old, decimal next) => new(summary, old, next, next - old, null, null, null);
        Assert.Equal(BulkPriceUpdateService.Token(list, Day, [Change(120, 126)]), BulkPriceUpdateService.Token(list, Day, [Change(120, 126)]));
        Assert.NotEqual(BulkPriceUpdateService.Token(list, Day, [Change(120, 126)]), BulkPriceUpdateService.Token(list, Day, [Change(121, 126)]));
        Assert.NotEqual(BulkPriceUpdateService.Token(list, Day, [Change(120, 126)]), BulkPriceUpdateService.Token(list, Day.AddDays(1), [Change(120, 126)]));
    }

    [Fact]
    public void TodayFollowsTheShopTimeZone()
    {
        var lateEvening = new DateTimeOffset(2026, 12, 5, 20, 0, 0, TimeSpan.Zero); // 01:30 on 6 Dec in India
        Assert.Equal(new DateOnly(2026, 12, 6), PricingContext.Today("Asia/Kolkata", lateEvening));
        Assert.Equal(new DateOnly(2026, 12, 5), PricingContext.Today(null, lateEvening));
        Assert.Equal(new DateOnly(2026, 12, 5), PricingContext.Today("Not/AZone", lateEvening));
    }

    private static (PriceChangeSet Changes, FakePricingRepository Repo, List<PriceListItem> Items, Guid Sku) NewChangeSet()
    {
        var repo = new FakePricingRepository();
        var list = new PriceList { PriceListCode = "R", PriceListName = "Retail", CurrencyCode = "INR", PriceListType = PriceListTypes.Retail, EffectiveFrom = Day };
        var items = new List<PriceListItem>();
        return (new PriceChangeSet(repo, list, items, null, PriceChangeSources.Manual, "test", null), repo, items, Guid.NewGuid());
    }

    /// <summary>Captures what the change set adds; nothing else is used by it.</summary>
    private sealed class FakePricingRepository : IPricingRepository
    {
        public List<SkuPriceHistory> History { get; } = [];

        public void AddHistory(SkuPriceHistory history) => History.Add(history);

        public void AddItem(PriceListItem item)
        {
        }

        public void AddPriceList(PriceList priceList) => throw new NotSupportedException();
        public Task<ShopPricingSettings?> GetShopSettingsAsync(Guid shopId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<List<PriceList>> ListPriceListsAsync(Guid shopId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PriceList?> GetPriceListAsync(Guid priceListId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task LockPriceListAsync(Guid priceListId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> PriceListCodeExistsAsync(Guid shopId, string code, Guid? excludePriceListId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<List<PriceList>> FindOverlappingDefaultsAsync(Guid shopId, DateOnly rangeStart, DateOnly? rangeEnd, Guid? excludePriceListId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PriceList?> FindDefaultPriceListAsync(Guid shopId, DateOnly asOf, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Dictionary<Guid, int>> CountPricedSkusAsync(IReadOnlyCollection<Guid> priceListIds, DateOnly asOf, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<List<PriceListItem>> ListActiveItemsAsync(Guid priceListId, IReadOnlyCollection<Guid>? productSkuIds, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PriceListItem?> FindEffectiveItemAsync(Guid priceListId, Guid productSkuId, DateOnly asOf, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<(List<ProductSku> Skus, List<PriceListItem> Items, int TotalCount)> SearchSkuPricesAsync(SkuPriceSearchCriteria criteria, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<List<ProductSku>> GetSkusAsync(IReadOnlyCollection<Guid> productSkuIds, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<List<ProductSku>> FindSkusByCodesAsync(IReadOnlyCollection<string> skuCodes, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<List<Guid>> ListSkuIdsAsync(SkuScope scope, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<(List<SkuPriceHistory> Items, int TotalCount)> SearchHistoryAsync(Guid? productSkuId, IReadOnlyCollection<Guid> priceListIds, int page, int pageSize, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Dictionary<Guid, string>> GetMemberNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
