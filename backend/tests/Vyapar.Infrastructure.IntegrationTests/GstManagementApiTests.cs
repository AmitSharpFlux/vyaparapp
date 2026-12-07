using System.Net;
using System.Net.Http.Json;
using System.Globalization;
using System.Text.Json.Nodes;
using static Vyapar.Infrastructure.IntegrationTests.ApiJson;

namespace Vyapar.Infrastructure.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public sealed class GstManagementApiTests(ApiTestFixture fixture)
{
    [Fact]
    public async Task RatesAreIsolatedByShopAndTenantAndEffectiveRatesCannotBeRewritten()
    {
        var (_, ownerToken, shopId, _) = await fixture.OnboardAsync("gst-owner");
        using var owner = fixture.Client(ownerToken);
        var branch = await ReadAsync(
            await owner.PostAsJsonAsync("/api/v1/shops", ShopTestData.Create(shopName: "GST branch")),
            HttpStatusCode.Created);
        var branchId = branch["shopId"]!.GetValue<Guid>();
        var code = $"GST{Guid.NewGuid():N}"[..10].ToUpperInvariant();
        var start = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-10);

        var created = await ReadAsync(await owner.PostAsJsonAsync($"/api/v1/shops/{shopId}/gst/rates", new
        {
            rateCode = code,
            rateName = "Test rate",
            ratePercentage = 5m,
            effectiveFrom = start,
            effectiveTo = (DateOnly?)null,
        }), HttpStatusCode.Created);
        var rateId = created["gstTaxRateId"]!.GetValue<Guid>();
        Assert.Single(await GetArrayAsync(owner, $"/api/v1/shops/{shopId}/gst/rates"));
        Assert.Empty(await GetArrayAsync(owner, $"/api/v1/shops/{branchId}/gst/rates"));

        var changed = await owner.PutAsJsonAsync($"/api/v1/shops/{shopId}/gst/rates/{rateId}", new
        {
            rateCode = code,
            rateName = "Changed historical rate",
            ratePercentage = 18m,
            effectiveFrom = start,
            effectiveTo = (DateOnly?)null,
        });
        Assert.Equal(HttpStatusCode.BadRequest, changed.StatusCode);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var nextStart = today.AddDays(21);
        var closed = await ReadAsync(await owner.PutAsJsonAsync($"/api/v1/shops/{shopId}/gst/rates/{rateId}", new
        {
            rateCode = code,
            rateName = "Test rate",
            ratePercentage = 5m,
            effectiveFrom = start,
            effectiveTo = nextStart.AddDays(-1),
        }), HttpStatusCode.OK);
        Assert.Equal(nextStart.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), closed["effectiveTo"]!.GetValue<string>());
        await ReadAsync(await owner.PostAsJsonAsync($"/api/v1/shops/{shopId}/gst/rates", new
        {
            rateCode = code,
            rateName = "Revised rate",
            ratePercentage = 12m,
            effectiveFrom = nextStart,
            effectiveTo = (DateOnly?)null,
        }), HttpStatusCode.Created);
        Assert.Equal(2, (await GetArrayAsync(owner, $"/api/v1/shops/{shopId}/gst/rates")).Count);
        Assert.Empty(await GetArrayAsync(owner, $"/api/v1/shops/{branchId}/gst/rates"));

        var (_, otherToken, _, _) = await fixture.OnboardAsync("gst-other-tenant");
        using var otherTenant = fixture.Client(otherToken);
        Assert.Equal(HttpStatusCode.NotFound, (await otherTenant.GetAsync($"/api/v1/shops/{shopId}/gst/rates")).StatusCode);
    }
}
