#pragma warning disable CA1861 // inline request payloads in tests
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using ClosedXML.Excel;
using Npgsql;
using static Vyapar.Infrastructure.IntegrationTests.ApiJson;

namespace Vyapar.Infrastructure.IntegrationTests;

/// <summary>Price lists, SKU prices, history, bulk changes, import/export and price resolution, with RLS enforced.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class PricingApiTests(ApiTestFixture fixture)
{
    private static readonly Guid Kg = Guid.Parse("00000000-0000-0000-0000-000000003001");
    private static readonly Guid Packet = Guid.Parse("00000000-0000-0000-0000-000000003008");
    private static readonly Guid Bag = Guid.Parse("00000000-0000-0000-0000-000000003010");

    [Fact]
    public async Task ShopsHaveSeveralPriceListsWithOneDefaultPerDate()
    {
        var (owner, catalogue) = await SetupAsync("pl-default");
        using var client = fixture.Client(owner.Token);

        var retail = await CreateList(client, "Retail", "retail", isDefault: true);
        var today = Today(retail);
        Assert.Equal("RETAIL", retail["priceListCode"]!.GetValue<string>());
        Assert.Equal("INR", retail["currencyCode"]!.GetValue<string>());
        Assert.True(retail["isEffectiveToday"]!.GetValue<bool>());
        var wholesale = await CreateList(client, "Wholesale", "wholesale");
        var lists = await GetArrayAsync(client, "/api/v1/price-lists");
        Assert.Equal(["RETAIL", "WHOLESALE"], lists.Select(l => l!["priceListCode"]!.GetValue<string>()));

        // A second default overlapping the first is refused; "set default" replaces it explicitly.
        var overlap = await ReadAsync(await client.PostAsJsonAsync("/api/v1/price-lists", new { priceListName = "Festive", priceListType = "special", isDefault = true, effectiveFrom = Date(today.AddDays(30)), effectiveTo = Date(today.AddDays(40)) }), HttpStatusCode.Conflict);
        Assert.Equal("default_price_list_overlap", overlap["code"]!.GetValue<string>());
        var switched = await ReadAsync(await client.PutAsync($"/api/v1/price-lists/{Id(wholesale)}/default", null), HttpStatusCode.OK);
        Assert.Equal(["RETAIL"], switched["replacedDefaults"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.False((await GetAsync(client, $"/api/v1/price-lists/{Id(retail)}"))["isDefault"]!.GetValue<bool>());

        // A default limited to a date range can coexist with other non-overlapping defaults.
        var future = await ReadAsync(await client.PostAsJsonAsync("/api/v1/price-lists", new { priceListName = "Next Year", priceListType = "retail", effectiveFrom = Date(today.AddYears(1)) }), HttpStatusCode.Created);
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/price-lists/{Id(wholesale)}", new { priceListName = "Wholesale", priceListCode = "WHOLESALE", priceListType = "wholesale", currencyCode = "INR", effectiveFrom = Date(today), effectiveTo = Date(today.AddYears(1).AddDays(-1)) }), HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsync($"/api/v1/price-lists/{Id(future)}/default", null)).StatusCode);
        Assert.True((await GetAsync(client, $"/api/v1/price-lists/{Id(wholesale)}"))["isDefault"]!.GetValue<bool>());

        // Validation.
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync("/api/v1/price-lists", new { priceListName = "Bad dates", priceListType = "retail", effectiveFrom = Date(today), effectiveTo = Date(today.AddDays(-1)) }), "EffectiveTo"));
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync("/api/v1/price-lists", new { priceListName = "Dollars", priceListType = "retail", currencyCode = "XYZ" }), "CurrencyCode"));
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync("/api/v1/price-lists", new { priceListName = "Dup", priceListCode = "retail", priceListType = "retail" }), "PriceListCode"));
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync("/api/v1/price-lists", new { priceListName = "Odd", priceListType = "vip" }), "PriceListType"));

        // The currency is fixed once a list has prices.
        await SetPrice(client, wholesale, catalogue.Rice1, 110m);
        Assert.Equal("currency_locked", (await ReadAsync(await client.PutAsJsonAsync($"/api/v1/price-lists/{Id(wholesale)}", new { priceListName = "Wholesale", priceListCode = "WHOLESALE", priceListType = "wholesale", currencyCode = "USD", effectiveFrom = Date(today) }), HttpStatusCode.Conflict))["code"]!.GetValue<string>());

        // Copy with a percentage: prices and history come along, the copy is not default.
        var copy = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/price-lists/{Id(wholesale)}/copy", new { priceListName = "Distributor", priceListType = "distributor", adjustmentPercent = -10 }), HttpStatusCode.Created);
        Assert.Equal(1, copy["copiedPriceCount"]!.GetValue<int>());
        Assert.False(copy["priceList"]!["isDefault"]!.GetValue<bool>());
        var copiedPrice = await Resolve(client, catalogue.Rice1, copy["priceList"]!["priceListId"]!.GetValue<Guid>());
        Assert.Equal(99m, copiedPrice["sellingPrice"]!.GetValue<decimal>());
    }

    [Fact]
    public async Task PriceChangesAreScheduledAndKeptInHistory()
    {
        var (owner, catalogue) = await SetupAsync("pl-history");
        using var client = fixture.Client(owner.Token);
        var retail = await CreateList(client, "Retail", "retail", isDefault: true);
        var today = Today(retail);
        var url = $"/api/v1/price-lists/{Id(retail)}/items";

        Assert.True((await SetPrice(client, retail, catalogue.Rice1, 120m))["changed"]!.GetValue<bool>());
        Assert.False((await SetPrice(client, retail, catalogue.Rice1, 120m, reason: "same"))["changed"]!.GetValue<bool>()); // no-op, no history
        Assert.NotNull(await ErrorsOf(client.PutAsJsonAsync(url, new { productSkuId = catalogue.Rice1, sellingPrice = 125 }), "Reason"));
        await SetPrice(client, retail, catalogue.Rice1, 125m, reason: "Supplier increase");

        // Prices are positive with at most 2 decimals, and never changed for past dates.
        Assert.NotNull(await ErrorsOf(client.PutAsJsonAsync(url, new { productSkuId = catalogue.Rice5, sellingPrice = -5 }), "SellingPrice"));
        Assert.NotNull(await ErrorsOf(client.PutAsJsonAsync(url, new { productSkuId = catalogue.Rice5, sellingPrice = 0 }), "SellingPrice"));
        Assert.NotNull(await ErrorsOf(client.PutAsJsonAsync(url, new { productSkuId = catalogue.Rice5, sellingPrice = 10.555 }), "SellingPrice"));
        Assert.NotNull(await ErrorsOf(client.PutAsJsonAsync(url, new { productSkuId = catalogue.Rice5, sellingPrice = 500, effectiveFrom = Date(today.AddDays(-1)) }), "EffectiveFrom"));
        Assert.NotNull(await ErrorsOf(client.PutAsJsonAsync(url, new { productSkuId = catalogue.Rice5, sellingPrice = 500, minSellingQuantity = 1.5 }), "MinSellingQuantity")); // whole bags

        // A future price is scheduled; today's price is unchanged until then.
        var scheduled = await SetPrice(client, retail, catalogue.Rice1, 130m, reason: "New season", from: today.AddDays(10));
        Assert.Equal(125m, scheduled["price"]!["currentPrice"]!["sellingPrice"]!.GetValue<decimal>());
        Assert.Equal(130m, scheduled["price"]!["scheduledPrices"]![0]!["sellingPrice"]!.GetValue<decimal>());
        Assert.Equal(125m, (await Resolve(client, catalogue.Rice1, asOf: today.AddDays(9)))["sellingPrice"]!.GetValue<decimal>());
        Assert.Equal(130m, (await Resolve(client, catalogue.Rice1, asOf: today.AddDays(10)))["sellingPrice"]!.GetValue<decimal>());

        var history = await GetAsync(client, $"/api/v1/pricing/history?productSkuId={catalogue.Rice1}");
        var rows = history["items"]!.AsArray();
        Assert.Equal(3, history["totalCount"]!.GetValue<int>());
        decimal? Price(JsonNode? value) => value?.GetValue<decimal>();
        Assert.Equal([(125m, 130m), (120m, 125m), ((decimal?)null, 120m)], rows.Select(r => (Price(r!["previousPrice"]), Price(r["newPrice"]))));
        Assert.Equal("Supplier increase", rows[1]!["reason"]!.GetValue<string>());
        Assert.Equal("RETAIL", rows[1]!["priceListCode"]!.GetValue<string>());
        Assert.NotNull(rows[1]!["changedByName"]);

        // Removing a price is also a recorded change, and resolution then reports the missing price.
        await ReadAsync(await client.PostAsJsonAsync($"{url}/{catalogue.Rice1}/remove", new { reason = "Discontinued" }), HttpStatusCode.OK);
        var missing = await Resolve(client, catalogue.Rice1);
        Assert.Equal("missing_price", missing["status"]!.GetValue<string>());
        Assert.Null(missing["sellingPrice"]);
        Assert.Equal("removed", (await GetAsync(client, $"/api/v1/pricing/history?productSkuId={catalogue.Rice1}"))["items"]![0]!["changeType"]!.GetValue<string>());

        var grid = await GetAsync(client, $"{url}?prices=unpriced");
        Assert.Equal(3, grid["totalCount"]!.GetValue<int>());
        Assert.Equal("INR", grid["currencyCode"]!.GetValue<string>());
    }

    [Fact]
    public async Task ResolutionUsesTheApplicableListAndNeverGuesses()
    {
        var (owner, catalogue) = await SetupAsync("pl-resolve");
        using var client = fixture.Client(owner.Token);

        var none = (await ReadAsync(await client.PostAsJsonAsync("/api/v1/pricing/resolve", new { productSkuId = catalogue.Rice1 }), HttpStatusCode.OK))[0]!;
        Assert.Equal("no_price_list", none["status"]!.GetValue<string>());

        var retail = await CreateList(client, "Retail", "retail", isDefault: true);
        var wholesale = await CreateList(client, "Wholesale", "wholesale");
        await SetPrice(client, retail, catalogue.Rice1, 120m);
        await SetPrice(client, retail, catalogue.Rice5, 575m);
        await SetPrice(client, wholesale, catalogue.Rice1, 110m);

        var results = await ReadAsync(await client.PostAsJsonAsync("/api/v1/pricing/resolve", new { productSkuIds = new[] { catalogue.Rice1, catalogue.Rice5, catalogue.Sugar1, Guid.NewGuid() } }), HttpStatusCode.OK);
        Assert.Equal(["priced", "priced", "missing_price", "sku_not_found"], results.AsArray().Select(r => r!["status"]!.GetValue<string>()));
        var rice1 = results[0]!;
        Assert.Equal(120m, rice1["sellingPrice"]!.GetValue<decimal>());
        Assert.Equal("INR", rice1["currencyCode"]!.GetValue<string>());
        Assert.Equal("default_price_list", rice1["pricingSource"]!.GetValue<string>());
        Assert.Equal(Id(retail), rice1["priceListId"]!.GetValue<Guid>());
        Assert.NotNull(rice1["priceListItemId"]);
        Assert.Null(results[2]!["sellingPrice"]); // never zero

        var selected = await Resolve(client, catalogue.Rice1, Id(wholesale));
        Assert.Equal(110m, selected["sellingPrice"]!.GetValue<decimal>());
        Assert.Equal("selected_price_list", selected["pricingSource"]!.GetValue<string>());
        Assert.Equal("missing_price", (await Resolve(client, catalogue.Rice5, Id(wholesale)))["status"]!.GetValue<string>()); // no fallback to retail

        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/price-lists/{Id(wholesale)}/activation", new { isActive = false }), HttpStatusCode.OK);
        Assert.Equal("price_list_not_applicable", (await Resolve(client, catalogue.Rice1, Id(wholesale)))["status"]!.GetValue<string>());
        Assert.Equal("price_list_not_applicable", (await Resolve(client, catalogue.Rice1, Guid.NewGuid()))["status"]!.GetValue<string>());
        Assert.Equal("no_price_list", (await Resolve(client, catalogue.Rice1, asOf: Today(retail).AddDays(-1)))["status"]!.GetValue<string>()); // before the list starts

        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/product-skus/{catalogue.Rice5}/activation", new { isActive = false }), HttpStatusCode.OK);
        Assert.Equal("sku_inactive", (await Resolve(client, catalogue.Rice5))["status"]!.GetValue<string>());
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/price-lists/{Id(retail)}/activation", new { isActive = false }), HttpStatusCode.OK);
        Assert.Equal("no_price_list", (await Resolve(client, catalogue.Rice1))["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task BulkChangesArePreviewedConfirmedAndAudited()
    {
        var (owner, catalogue) = await SetupAsync("pl-bulk");
        using var client = fixture.Client(owner.Token);
        var retail = await CreateList(client, "Retail", "retail", isDefault: true);
        await SetPrice(client, retail, catalogue.Rice1, 120m);
        await SetPrice(client, retail, catalogue.Rice5, 575m);
        await SetPrice(client, retail, catalogue.Sugar1, 45m);
        var bulk = $"/api/v1/price-lists/{Id(retail)}/bulk-updates";

        // +5 % on the Rice category only.
        var request = new { mode = "percentage", value = 5, categoryId = catalogue.RiceCategory, reason = "Monsoon increase" };
        var preview = await ReadAsync(await client.PostAsJsonAsync($"{bulk}/preview", request), HttpStatusCode.OK);
        Assert.Equal(2, preview["changeCount"]!.GetValue<int>());
        Assert.Equal(["120.00→126.00", "575.00→603.75"], preview["changes"]!.AsArray().Select(c => $"{c!["oldPrice"]!.GetValue<decimal>():0.00}→{c["newPrice"]!.GetValue<decimal>():0.00}").Order(StringComparer.Ordinal));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"{bulk}/apply", request)).StatusCode); // must confirm a preview
        var applied = await ReadAsync(await client.PostAsJsonAsync($"{bulk}/apply", new { request.mode, request.value, request.categoryId, request.reason, previewToken = preview["previewToken"]!.GetValue<string>() }), HttpStatusCode.OK);
        Assert.Equal(2, applied["appliedCount"]!.GetValue<int>());
        Assert.Equal(126m, (await Resolve(client, catalogue.Rice1))["sellingPrice"]!.GetValue<decimal>());
        Assert.Equal(45m, (await Resolve(client, catalogue.Sugar1))["sellingPrice"]!.GetValue<decimal>());
        var history = await GetAsync(client, $"/api/v1/pricing/history?priceListId={Id(retail)}");
        Assert.Equal(2, history["items"]!.AsArray().Count(h => h!["changeSource"]!.GetValue<string>() == "bulk" && h["operationId"]!.GetValue<Guid>() == applied["operationId"]!.GetValue<Guid>()));

        // −₹2 on everything; a price change after the preview invalidates its token.
        var minusTwo = new { mode = "fixed_amount", value = -2, reason = "Promotion" };
        var preview2 = await ReadAsync(await client.PostAsJsonAsync($"{bulk}/preview", minusTwo), HttpStatusCode.OK);
        Assert.Equal(3, preview2["changeCount"]!.GetValue<int>());
        await SetPrice(client, retail, catalogue.Sugar1, 46m, reason: "Correction");
        Assert.Equal("preview_outdated", (await ReadAsync(await client.PostAsJsonAsync($"{bulk}/apply", new { minusTwo.mode, minusTwo.value, minusTwo.reason, previewToken = preview2["previewToken"]!.GetValue<string>() }), HttpStatusCode.Conflict))["code"]!.GetValue<string>());
        Assert.Equal(46m, (await Resolve(client, catalogue.Sugar1))["sellingPrice"]!.GetValue<decimal>());

        // Changes that would make a price zero or negative are reported, and nothing is applied.
        var tooMuch = new { mode = "fixed_amount", value = -50, reason = "Oops" };
        var bad = await ReadAsync(await client.PostAsJsonAsync($"{bulk}/preview", tooMuch), HttpStatusCode.OK);
        Assert.Single(bad["errors"]!.AsArray()); // sugar 46 → -4
        Assert.Equal("invalid_prices", (await ReadAsync(await client.PostAsJsonAsync($"{bulk}/apply", new { tooMuch.mode, tooMuch.value, tooMuch.reason, previewToken = bad["previewToken"]!.GetValue<string>() }), HttpStatusCode.Conflict))["code"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"{bulk}/preview", new { mode = "percentage", value = -100, reason = "x" })).StatusCode);

        // Rounding to whole rupees, and bulk editing of chosen SKUs.
        var rounded = await ReadAsync(await client.PostAsJsonAsync($"{bulk}/preview", new { mode = "percentage", value = 5, roundTo = 1, productSkuIds = new[] { catalogue.Rice1 }, reason = "Round" }), HttpStatusCode.OK);
        Assert.Equal(132m, rounded["changes"]![0]!["newPrice"]!.GetValue<decimal>()); // 126 × 1.05 = 132.3
        var grid = new { mode = "set", items = new object[] { new { productSkuId = catalogue.Rice1, sellingPrice = 130 }, new { productSkuId = catalogue.Sugar1, sellingPrice = 46 } }, reason = "Weekly review" };
        var gridPreview = await ReadAsync(await client.PostAsJsonAsync($"{bulk}/preview", grid), HttpStatusCode.OK);
        Assert.Equal(1, gridPreview["changeCount"]!.GetValue<int>());
        Assert.Equal(1, gridPreview["unchangedCount"]!.GetValue<int>());
        await ReadAsync(await client.PostAsJsonAsync($"{bulk}/apply", new { grid.mode, grid.items, grid.reason, previewToken = gridPreview["previewToken"]!.GetValue<string>() }), HttpStatusCode.OK);
        Assert.Equal(130m, (await Resolve(client, catalogue.Rice1))["sellingPrice"]!.GetValue<decimal>());
    }

    [Fact]
    public async Task ImportValidatesPreviewsAndRoundTripsExports()
    {
        var (owner, catalogue) = await SetupAsync("pl-import");
        using var client = fixture.Client(owner.Token);
        var retail = await CreateList(client, "Retail", "retail", isDefault: true);
        var today = Today(retail);
        await SetPrice(client, retail, catalogue.Rice1, 120m);
        var url = $"/api/v1/price-lists/{Id(retail)}/import";
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/price-lists/import/template?format=csv")).StatusCode);

        var bad = $"SkuCode,SellingPrice,MinSellingQuantity,EffectiveFrom\nRICE-1KG,125,,\nNOPE,10,,\nRICE-5KG,-1,,\nSUGAR-1KG,45,,31-31-2026\nrice-1kg,126,,\n";
        var preview = await ReadAsync(await client.PostAsync(url, Csv(bad)), HttpStatusCode.OK);
        Assert.False(preview["committed"]!.GetValue<bool>());
        var cells = preview["errors"]!.AsArray().Select(e => $"{e!["row"]}:{e["column"]}").ToArray();
        Assert.Equal(["3:SkuCode", "4:SellingPrice", "5:EffectiveFrom", "6:SkuCode"], cells);
        Assert.False((await ReadAsync(await client.PostAsync($"{url}?commit=true&reason=Test", Csv(bad)), HttpStatusCode.OK))["committed"]!.GetValue<bool>());
        Assert.Equal(120m, (await Resolve(client, catalogue.Rice1))["sellingPrice"]!.GetValue<decimal>()); // all or nothing

        var good = $"SkuCode,SellingPrice,MinSellingQuantity,EffectiveFrom\nRICE-1KG,\"1,25\",,\nRICE-5KG,₹575.50,2,{today.AddDays(3):yyyy-MM-dd}\nSUGAR-1KG,45,,\n";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync($"{url}?commit=true", Csv(good))).StatusCode); // reason required
        var fixedGood = good.Replace("\"1,25\"", "125", StringComparison.Ordinal);
        var committed = await ReadAsync(await client.PostAsync($"{url}?commit=true&reason=Supplier%20list", Csv(fixedGood)), HttpStatusCode.OK);
        Assert.True(committed["committed"]!.GetValue<bool>());
        Assert.Equal(3, committed["changeCount"]!.GetValue<int>());
        Assert.Equal(575.50m, (await Resolve(client, catalogue.Rice5, asOf: today.AddDays(3)))["sellingPrice"]!.GetValue<decimal>());
        Assert.Equal("import", (await GetAsync(client, $"/api/v1/pricing/history?productSkuId={catalogue.Sugar1}"))["items"]![0]!["changeSource"]!.GetValue<string>());

        // Export → import of the same file changes nothing.
        var export = await client.GetAsync($"/api/v1/price-lists/{Id(retail)}/export?format=xlsx");
        var bytes = await export.Content.ReadAsByteArrayAsync();
        using (var workbook = new XLWorkbook(new MemoryStream(bytes)))
        {
            var sheet = workbook.Worksheets.First();
            Assert.Equal("SkuCode", sheet.Cell(1, 1).GetString());
            Assert.Equal("INR", sheet.Cell(2, 9).GetString());
        }

        var reimport = await ReadAsync(await client.PostAsync(url, ApiTestFiles.File(bytes, "prices.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")), HttpStatusCode.OK);
        Assert.Empty(reimport["errors"]!.AsArray());
        Assert.Equal(0, reimport["changeCount"]!.GetValue<int>());
        Assert.Equal(2, reimport["unchangedCount"]!.GetValue<int>()); // RICE-1KG and SUGAR-1KG are priced today; RICE-5KG only from day 3
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync(url, ApiTestFiles.File("x"u8.ToArray(), "prices.txt", "text/plain"))).StatusCode);
    }

    [Fact]
    public async Task ConcurrentPriceChangesAreSerializedWithACompleteHistory()
    {
        var (owner, catalogue) = await SetupAsync("pl-concurrent");
        using var setup = fixture.Client(owner.Token);
        var retail = await CreateList(setup, "Retail", "retail", isDefault: true);
        await SetPrice(setup, retail, catalogue.Rice1, 100m);

        var updates = Enumerable.Range(1, 10).Select(async i =>
        {
            using var client = fixture.Client(owner.Token);
            return await client.PutAsJsonAsync($"/api/v1/price-lists/{Id(retail)}/items", new { productSkuId = catalogue.Rice1, sellingPrice = 100 + i, reason = $"Update {i}" });
        });
        var responses = await Task.WhenAll(updates);
        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));

        var history = (await GetAsync(setup, $"/api/v1/pricing/history?productSkuId={catalogue.Rice1}&pageSize=50"))["items"]!.AsArray().Reverse().ToList();
        Assert.Equal(11, history.Count);
        for (var i = 1; i < history.Count; i++)
        {
            // Each change records the price the previous change set: nothing lost or interleaved.
            Assert.Equal(history[i - 1]!["newPrice"]!.GetValue<decimal>(), history[i]!["previousPrice"]!.GetValue<decimal>());
        }

        Assert.Equal(history[^1]!["newPrice"]!.GetValue<decimal>(), (await Resolve(setup, catalogue.Rice1))["sellingPrice"]!.GetValue<decimal>());
        var grid = await GetAsync(setup, $"/api/v1/price-lists/{Id(retail)}/items?prices=priced");
        Assert.Equal(1, grid["totalCount"]!.GetValue<int>()); // one current price, no overlapping rows
    }

    [Fact]
    public async Task PermissionsSeparateViewingManagingAndBulkWork()
    {
        var (owner, catalogue) = await SetupAsync("pl-perms");
        using var ownerClient = fixture.Client(owner.Token);
        var retail = await CreateList(ownerClient, "Retail", "retail", isDefault: true);
        await SetPrice(ownerClient, retail, catalogue.Rice1, 120m);

        var sales = await fixture.CreateUserAsync("sales");
        var cashier = await fixture.CreateUserAsync("cashier");
        var manager = await fixture.CreateUserAsync("manager");
        await fixture.AddMemberAsync(owner.TenantId, sales.UserId, "sales_staff");
        await fixture.AddMemberAsync(owner.TenantId, cashier.UserId, "cashier");
        await fixture.AddMemberAsync(owner.TenantId, manager.UserId, "shop_manager");
        var bulk = new { mode = "percentage", value = 5, reason = "x" };

        using var salesClient = fixture.Client(fixture.Token(sales, owner.TenantId, owner.ShopId));
        Assert.Equal(HttpStatusCode.OK, (await salesClient.GetAsync("/api/v1/price-lists")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await salesClient.PostAsJsonAsync("/api/v1/pricing/resolve", new { productSkuId = catalogue.Rice1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await salesClient.PostAsJsonAsync("/api/v1/price-lists", new { priceListName = "X", priceListType = "retail" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await salesClient.PutAsJsonAsync($"/api/v1/price-lists/{Id(retail)}/items", new { productSkuId = catalogue.Rice1, sellingPrice = 1, reason = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await salesClient.PostAsJsonAsync($"/api/v1/price-lists/{Id(retail)}/bulk-updates/preview", bulk)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await salesClient.GetAsync($"/api/v1/price-lists/{Id(retail)}/export")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await salesClient.PostAsync($"/api/v1/price-lists/{Id(retail)}/import", Csv("SkuCode,SellingPrice\n"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await salesClient.GetAsync($"/api/v1/pricing/history?productSkuId={catalogue.Rice1}")).StatusCode);

        using var cashierClient = fixture.Client(fixture.Token(cashier, owner.TenantId, owner.ShopId));
        Assert.Equal(HttpStatusCode.Forbidden, (await cashierClient.GetAsync("/api/v1/price-lists")).StatusCode);

        using var managerClient = fixture.Client(fixture.Token(manager, owner.TenantId, owner.ShopId));
        Assert.Equal(HttpStatusCode.OK, (await managerClient.PostAsJsonAsync($"/api/v1/price-lists/{Id(retail)}/bulk-updates/preview", bulk)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await managerClient.GetAsync($"/api/v1/pricing/history?productSkuId={catalogue.Rice1}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await managerClient.GetAsync($"/api/v1/price-lists/{Id(retail)}/export?format=csv")).StatusCode);
    }

    [Fact]
    public async Task PriceListsAreIsolatedByShopAndBusiness()
    {
        var (owner, catalogue) = await SetupAsync("pl-isolation");
        using var client = fixture.Client(owner.Token);
        var retail = await CreateList(client, "Retail", "retail", isDefault: true);
        await SetPrice(client, retail, catalogue.Rice1, 120m);

        // Another shop of the same business has its own price lists.
        var branch = await ReadAsync(await client.PostAsJsonAsync("/api/v1/shops", ShopTestData.Create(shopName: "Branch")), HttpStatusCode.Created);
        var session = await ReadAsync(await client.PostAsync($"/api/v1/shops/{branch["shopId"]}/select", null), HttpStatusCode.OK);
        using var branchClient = fixture.Client(session["accessToken"]!.GetValue<string>());
        Assert.Empty(await GetArrayAsync(branchClient, "/api/v1/price-lists"));
        Assert.Equal(HttpStatusCode.NotFound, (await branchClient.GetAsync($"/api/v1/price-lists/{Id(retail)}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await branchClient.PutAsJsonAsync($"/api/v1/price-lists/{Id(retail)}/items", new { productSkuId = catalogue.Rice1, sellingPrice = 1, reason = "x" })).StatusCode);
        Assert.Equal("price_list_not_applicable", (await Resolve(branchClient, catalogue.Rice1, Id(retail)))["status"]!.GetValue<string>());
        Assert.Equal("no_price_list", (await Resolve(branchClient, catalogue.Rice1))["status"]!.GetValue<string>());
        Assert.Equal(0, (await GetAsync(branchClient, $"/api/v1/pricing/history?productSkuId={catalogue.Rice1}"))["totalCount"]!.GetValue<int>());
        var branchList = await CreateList(branchClient, "Retail", "retail", isDefault: true); // same code, other shop
        Assert.Equal("RETAIL", branchList["priceListCode"]!.GetValue<string>());

        // Another business cannot see the lists or price its SKUs.
        var other = await fixture.OnboardAsync("pl-isolation-other");
        using var otherClient = fixture.Client(other.Token);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync($"/api/v1/price-lists/{Id(retail)}")).StatusCode);
        var otherList = await CreateList(otherClient, "Retail", "retail", isDefault: true);
        Assert.NotNull(await ErrorsOf(otherClient.PutAsJsonAsync($"/api/v1/price-lists/{Id(otherList)}/items", new { productSkuId = catalogue.Rice1, sellingPrice = 10 }), "ProductSkuId"));
        Assert.Equal("sku_not_found", (await Resolve(otherClient, catalogue.Rice1))["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task DatabaseKeepsHistoryAppendOnlyAndPricesConsistent()
    {
        var (owner, catalogue) = await SetupAsync("pl-db");
        using var client = fixture.Client(owner.Token);
        var retail = await CreateList(client, "Retail", "retail", isDefault: true);
        var today = Today(retail);
        await SetPrice(client, retail, catalogue.Rice1, 120m);
        var other = await fixture.OnboardAsync("pl-db-other");

        // History cannot be edited or deleted, not even by a privileged connection.
        var update = $"UPDATE sku_price_history SET new_price = 1 WHERE product_sku_id = '{catalogue.Rice1}'";
        Assert.Equal(PostgresErrorCodes.RestrictViolation, (await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(update))).SqlState);
        var delete = $"DELETE FROM sku_price_history WHERE product_sku_id = '{catalogue.Rice1}'";
        Assert.Equal(PostgresErrorCodes.RestrictViolation, (await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(delete))).SqlState);

        // Overlapping prices for one SKU, overlapping default lists, negative prices and cross-business SKUs are refused.
        var overlap = $"INSERT INTO price_list_items(price_list_item_id,tenant_id,price_list_id,product_sku_id,selling_price,effective_from,is_active,created_at,updated_at) VALUES(gen_random_uuid(),'{owner.TenantId}','{Id(retail)}','{catalogue.Rice1}',99,'{today:yyyy-MM-dd}',true,now(),now())";
        Assert.Equal(PostgresErrorCodes.ExclusionViolation, (await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(overlap))).SqlState);
        var secondDefault = $"INSERT INTO price_lists(price_list_id,tenant_id,shop_id,price_list_code,price_list_name,currency_code,price_list_type,effective_from,is_default,is_active,created_at,updated_at) VALUES(gen_random_uuid(),'{owner.TenantId}','{owner.ShopId}','X','X','INR','retail','{today.AddDays(5):yyyy-MM-dd}',true,true,now(),now())";
        Assert.Equal(PostgresErrorCodes.ExclusionViolation, (await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(secondDefault))).SqlState);
        var negative = $"INSERT INTO price_list_items(price_list_item_id,tenant_id,price_list_id,product_sku_id,selling_price,effective_from,is_active,created_at,updated_at) VALUES(gen_random_uuid(),'{owner.TenantId}','{Id(retail)}','{catalogue.Rice5}',-1,'{today:yyyy-MM-dd}',true,now(),now())";
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(negative))).SqlState);
        var crossTenant = $"INSERT INTO price_list_items(price_list_item_id,tenant_id,price_list_id,product_sku_id,selling_price,effective_from,is_active,created_at,updated_at) VALUES(gen_random_uuid(),'{owner.TenantId}','{Id(retail)}','{Guid.NewGuid()}',10,'{today:yyyy-MM-dd}',true,now(),now())";
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, (await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(crossTenant))).SqlState);

        await using var app = new NpgsqlConnection(ApiTestFixture.AppConnectionString);
        await app.OpenAsync();
        await using (var tx = await app.BeginTransactionAsync())
        {
            await new NpgsqlCommand($"SELECT set_config('app.current_tenant_id','{other.TenantId}',true)", app, tx).ExecuteNonQueryAsync();
            Assert.Equal(0L, await new NpgsqlCommand("SELECT count(*) FROM price_lists", app, tx).ExecuteScalarAsync());
            Assert.Equal(0L, await new NpgsqlCommand("SELECT count(*) FROM price_list_items", app, tx).ExecuteScalarAsync());
            Assert.Equal(0L, await new NpgsqlCommand("SELECT count(*) FROM sku_price_history", app, tx).ExecuteScalarAsync());
        }

        // Even within its own business the application role can only read and add history rows.
        await using (var tx = await app.BeginTransactionAsync())
        {
            await new NpgsqlCommand($"SELECT set_config('app.current_tenant_id','{owner.TenantId}',true)", app, tx).ExecuteNonQueryAsync();
            Assert.Equal(1L, await new NpgsqlCommand("SELECT count(*) FROM sku_price_history", app, tx).ExecuteScalarAsync());
            // No UPDATE/DELETE policy exists, so such statements match no rows at all.
            Assert.Equal(0, await new NpgsqlCommand("DELETE FROM sku_price_history", app, tx).ExecuteNonQueryAsync());
            Assert.Equal(0, await new NpgsqlCommand("UPDATE sku_price_history SET reason = 'x'", app, tx).ExecuteNonQueryAsync());
            Assert.Equal(1L, await new NpgsqlCommand("SELECT count(*) FROM sku_price_history", app, tx).ExecuteScalarAsync());
        }
    }

    private sealed record Catalogue(Guid RiceCategory, Guid Rice1, Guid Rice5, Guid Sugar1);

    /// <summary>Rice (1 kg packet RICE-1KG, 5 kg bag RICE-5KG) in category Rice; Sugar (SUGAR-1KG) in category Sugar.</summary>
    private async Task<(OnboardedOwner Owner, Catalogue Catalogue)> SetupAsync(string label)
    {
        var owner = await fixture.OnboardAsync(label);
        using var client = fixture.Client(owner.Token);
        var riceCategory = (await ReadAsync(await client.PostAsJsonAsync("/api/v1/product-categories", new { categoryName = "Rice" }), HttpStatusCode.Created))["productCategoryId"]!.GetValue<Guid>();
        var sugarCategory = (await ReadAsync(await client.PostAsJsonAsync("/api/v1/product-categories", new { categoryName = "Sugar" }), HttpStatusCode.Created))["productCategoryId"]!.GetValue<Guid>();
        var rice = await Product(client, "Rice", riceCategory);
        var sugar = await Product(client, "Sugar", sugarCategory);
        var rice1 = await Sku(client, rice, Packet, 1, "RICE-1KG");
        var rice5 = await Sku(client, rice, Bag, 5, "RICE-5KG");
        var sugar1 = await Sku(client, sugar, Packet, 1, "SUGAR-1KG");
        return (owner, new Catalogue(riceCategory, rice1, rice5, sugar1));
    }

    private static async Task<Guid> Product(HttpClient client, string name, Guid category) =>
        (await ReadAsync(await client.PostAsJsonAsync("/api/v1/products", new { productName = name, productCategoryId = category, baseUnitId = Kg }), HttpStatusCode.Created))["productId"]!.GetValue<Guid>();

    private static async Task<Guid> Sku(HttpClient client, Guid product, Guid sellingUnit, decimal kg, string code)
    {
        var packaging = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/products/{product}/packaging", new { packagingType = "fixed", sellingUnitId = sellingUnit, packQuantity = kg, packUnitId = Kg }), HttpStatusCode.Created);
        return (await ReadAsync(await client.PostAsJsonAsync($"/api/v1/products/{product}/skus", new { productPackagingOptionId = packaging["productPackagingOptionId"]!.GetValue<Guid>(), skuCode = code }), HttpStatusCode.Created))["productSkuId"]!.GetValue<Guid>();
    }

    private static async Task<JsonNode> CreateList(HttpClient client, string name, string type, bool isDefault = false) =>
        await ReadAsync(await client.PostAsJsonAsync("/api/v1/price-lists", new { priceListName = name, priceListType = type, isDefault }), HttpStatusCode.Created);

    private static async Task<JsonNode> SetPrice(HttpClient client, JsonNode list, Guid sku, decimal price, string? reason = null, DateOnly? from = null) =>
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/price-lists/{Id(list)}/items", new { productSkuId = sku, sellingPrice = price, reason, effectiveFrom = from is null ? null : Date(from.Value) }), HttpStatusCode.OK);

    private static async Task<JsonNode> Resolve(HttpClient client, Guid sku, Guid? priceListId = null, DateOnly? asOf = null) =>
        (await ReadAsync(await client.PostAsJsonAsync("/api/v1/pricing/resolve", new { productSkuId = sku, priceListId, asOfDate = asOf is null ? null : Date(asOf.Value) }), HttpStatusCode.OK))[0]!;

    private static async Task<JsonNode?> ErrorsOf(Task<HttpResponseMessage> request, string field) =>
        (await ReadAsync(await request, HttpStatusCode.BadRequest))["errors"]![field];

    private static MultipartFormDataContent Csv(string content) => ApiTestFiles.File(Encoding.UTF8.GetBytes(content), "prices.csv", "text/csv");

    private static DateOnly Today(JsonNode list) => DateOnly.Parse(list["effectiveFrom"]!.GetValue<string>(), CultureInfo.InvariantCulture);

    private static string Date(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static Guid Id(JsonNode list) => (list["priceListId"] ?? list["priceList"]!["priceListId"])!.GetValue<Guid>();
}
