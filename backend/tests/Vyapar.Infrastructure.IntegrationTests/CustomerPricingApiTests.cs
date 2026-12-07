#pragma warning disable CA1861 // inline request payloads in tests
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Npgsql;
using static Vyapar.Infrastructure.IntegrationTests.ApiJson;

namespace Vyapar.Infrastructure.IntegrationTests;

/// <summary>Customer-specific, customer-type and price-list-assignment pricing through the real API, with RLS enforced.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class CustomerPricingApiTests(ApiTestFixture fixture)
{
    private static readonly Guid Kg = Guid.Parse("00000000-0000-0000-0000-000000003001");
    private static readonly Guid Packet = Guid.Parse("00000000-0000-0000-0000-000000003008");
    private static readonly Guid Bag = Guid.Parse("00000000-0000-0000-0000-000000003010");
    private static readonly Guid RetailType = Guid.Parse("00000000-0000-0000-0000-000000002001");
    private static readonly Guid WholesaleType = Guid.Parse("00000000-0000-0000-0000-000000002002");
    private static readonly Guid DistributorType = Guid.Parse("00000000-0000-0000-0000-000000002004");

    [Fact]
    public async Task PriorityChainGivesEachCustomerTheRightPrice()
    {
        var s = await SetupAsync("cp-priority");
        using var client = fixture.Client(s.Owner.Token);
        var a = await CreateCustomer(client, "Customer A", "9810000001", RetailType);
        var b = await CreateCustomer(client, "Customer B", "9810000002", WholesaleType);
        var c = await CreateCustomer(client, "Customer C", "9810000003", DistributorType);
        var d = await CreateCustomer(client, "Customer D", "9810000004", RetailType);

        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/customers/{a}/sku-prices", new { productSkuId = s.Rice1, sellingPrice = 115, reason = "Loyal customer" }), HttpStatusCode.Created);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/customers/{b}/price-list-assignments", new { priceListId = s.Wholesale }), HttpStatusCode.OK);
        await ReadAsync(await client.PostAsJsonAsync("/api/v1/customer-type-prices", new { customerTypeId = DistributorType, productSkuId = s.Rice1, ruleType = "fixed_price", value = 105, description = "Distributor rate" }), HttpStatusCode.Created);

        var expected = new[] { (a, 115m, "CUSTOMER_SPECIFIC"), (b, 110m, "CUSTOMER_PRICE_LIST"), (c, 105m, "CUSTOMER_TYPE"), (d, 120m, "SHOP_DEFAULT_PRICE_LIST") };
        foreach (var (customer, price, source) in expected)
        {
            var result = await Resolve(client, s.Rice1, customer);
            Assert.Equal("priced", result["status"]!.GetValue<string>());
            Assert.Equal(price, result["sellingPrice"]!.GetValue<decimal>());
            Assert.Equal(source, result["pricingSource"]!.GetValue<string>());
            Assert.Equal("INR", result["currencyCode"]!.GetValue<string>());
            Assert.NotEmpty(result["explanation"]!.AsArray());
        }

        var forA = await Resolve(client, s.Rice1, a, quantity: 3);
        Assert.Equal(120m, forA["basePrice"]!.GetValue<decimal>());
        Assert.Equal(5m, forA["discountAmount"]!.GetValue<decimal>());
        Assert.Equal(345m, forA["lineAmount"]!.GetValue<decimal>());
        Assert.Equal("customer_sku_price", forA["appliedRule"]!["ruleKind"]!.GetValue<string>());
        Assert.Equal(b, (await Resolve(client, s.Rice1, b))["customerId"]!.GetValue<Guid>());

        // The standard price list is untouched by customer pricing.
        Assert.Equal(120m, (await Resolve(client, s.Rice1, null))["sellingPrice"]!.GetValue<decimal>());
        var rows = await GetAsync(client, $"/api/v1/price-lists/{s.Retail}/items?prices=priced");
        Assert.Equal(120m, rows["items"]!.AsArray().Single(r => r!["sku"]!["skuCode"]!.GetValue<string>() == "RICE-1KG")!["currentPrice"]!["sellingPrice"]!.GetValue<decimal>());

        var list = await GetArrayAsync(client, $"/api/v1/customers/{a}/sku-prices");
        Assert.Equal(115m, list[0]!["sellingPrice"]!.GetValue<decimal>());
        Assert.Equal(120m, list[0]!["standardPrice"]!.GetValue<decimal>()); // shown side by side
    }

    [Fact]
    public async Task QuantitiesAndDatesSelectCustomerRules()
    {
        var s = await SetupAsync("cp-quantity");
        using var client = fixture.Client(s.Owner.Token);
        var a = await CreateCustomer(client, "Quantity Buyer", "9820000001", RetailType);
        var url = $"/api/v1/customers/{a}/sku-prices";
        var small = await ReadAsync(await client.PostAsJsonAsync(url, new { productSkuId = s.Rice1, sellingPrice = 115, maxQuantity = 9, reason = "Small orders" }), HttpStatusCode.Created);
        await ReadAsync(await client.PostAsJsonAsync(url, new { productSkuId = s.Rice1, sellingPrice = 112, minQuantity = 10, reason = "Bulk orders" }), HttpStatusCode.Created);
        Assert.Equal(115m, (await Resolve(client, s.Rice1, a, quantity: 9))["sellingPrice"]!.GetValue<decimal>());
        Assert.Equal(112m, (await Resolve(client, s.Rice1, a, quantity: 10))["sellingPrice"]!.GetValue<decimal>());

        // Overlapping dates and quantities are refused; nothing is picked arbitrarily.
        var conflict = await ReadAsync(await client.PostAsJsonAsync(url, new { productSkuId = s.Rice1, sellingPrice = 111, minQuantity = 5, maxQuantity = 20, reason = "Overlap" }), HttpStatusCode.Conflict);
        Assert.Equal("rule_conflict", conflict["code"]!.GetValue<string>());
        Assert.Equal(2, conflict["details"]!.AsArray().Count);

        // Validation: dates, quantities, prices, whole bags.
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync(url, new { productSkuId = s.Rice25, sellingPrice = 2800, effectiveFrom = Date(s.Today.AddDays(-1)), reason = "x" }), "EffectiveFrom"));
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync(url, new { productSkuId = s.Rice25, sellingPrice = 2800, effectiveFrom = Date(s.Today.AddDays(5)), effectiveTo = Date(s.Today.AddDays(2)), reason = "x" }), "EffectiveTo"));
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync(url, new { productSkuId = s.Rice25, sellingPrice = 2800, minQuantity = 10, maxQuantity = 5, reason = "x" }), "MaxQuantity"));
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync(url, new { productSkuId = s.Rice25, sellingPrice = 2800, minQuantity = 1.5, reason = "x" }), "MinQuantity"));
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync(url, new { productSkuId = s.Rice25, sellingPrice = -1, reason = "x" }), "SellingPrice"));

        // A future rule applies from its start date only.
        await ReadAsync(await client.PostAsJsonAsync(url, new { productSkuId = s.Rice25, sellingPrice = 2750, effectiveFrom = Date(s.Today.AddDays(5)), reason = "Next month deal" }), HttpStatusCode.Created);
        Assert.Equal(2900m, (await Resolve(client, s.Rice25, a))["sellingPrice"]!.GetValue<decimal>());
        Assert.Equal(2750m, (await Resolve(client, s.Rice25, a, date: s.Today.AddDays(5)))["sellingPrice"]!.GetValue<decimal>());

        // Updates and deactivation are recorded; deactivated rules no longer apply.
        var ruleId = small["customerSkuPriceId"]!.GetValue<Guid>();
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/customer-sku-prices/{ruleId}", new { sellingPrice = 114, maxQuantity = 9, effectiveFrom = Date(s.Today), reason = "Revised" }), HttpStatusCode.OK);
        Assert.Equal(114m, (await Resolve(client, s.Rice1, a, quantity: 2))["sellingPrice"]!.GetValue<decimal>());
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/customer-sku-prices/{ruleId}/activation", new { isActive = false, reason = "Deal ended" }), HttpStatusCode.OK);
        Assert.Equal(120m, (await Resolve(client, s.Rice1, a, quantity: 2))["sellingPrice"]!.GetValue<decimal>());

        var history = await GetAsync(client, $"/api/v1/customer-pricing/history?customerId={a}");
        var actions = history["items"]!.AsArray().Where(h => h!["ruleId"]!.GetValue<Guid>() == ruleId).Select(h => h!["action"]!.GetValue<string>()).ToArray();
        Assert.Equal(["deactivated", "updated", "created"], actions);
        var updated = history["items"]!.AsArray().Single(h => h!["ruleId"]!.GetValue<Guid>() == ruleId && h["action"]!.GetValue<string>() == "updated")!;
        Assert.Equal((115m, 114m), (updated["previousPrice"]!.GetValue<decimal>(), updated["newPrice"]!.GetValue<decimal>()));
        Assert.Equal("Revised", updated["reason"]!.GetValue<string>());
        Assert.NotNull(updated["changedByName"]);
    }

    [Fact]
    public async Task CustomerTypeRulesUseDiscountsAndPriorities()
    {
        var s = await SetupAsync("cp-type");
        using var client = fixture.Client(s.Owner.Token);
        var e = await CreateCustomer(client, "Wholesale Buyer", "9830000001", WholesaleType);
        const string url = "/api/v1/customer-type-prices";

        var percent = await ReadAsync(await client.PostAsJsonAsync(url, new { customerTypeId = WholesaleType, productSkuId = s.Rice1, ruleType = "percentage_discount", value = 10, description = "Wholesale 10%" }), HttpStatusCode.Created);
        var result = await Resolve(client, s.Rice1, e);
        Assert.Equal((108m, "CUSTOMER_TYPE"), (result["sellingPrice"]!.GetValue<decimal>(), result["pricingSource"]!.GetValue<string>()));
        Assert.Equal(12m, result["discountAmount"]!.GetValue<decimal>());
        Assert.Equal(10m, result["appliedRule"]!["discountPercent"]!.GetValue<decimal>());

        // Same priority and overlapping: refused. A different priority decides between overlapping rules.
        Assert.Equal("rule_conflict", (await ReadAsync(await client.PostAsJsonAsync(url, new { customerTypeId = WholesaleType, productSkuId = s.Rice1, ruleType = "amount_discount", value = 5, description = "Flat 5" }), HttpStatusCode.Conflict))["code"]!.GetValue<string>());
        await ReadAsync(await client.PostAsJsonAsync(url, new { customerTypeId = WholesaleType, productSkuId = s.Rice1, ruleType = "amount_discount", value = 5, priority = 10, description = "Flat 5" }), HttpStatusCode.Created);
        Assert.Equal(115m, (await Resolve(client, s.Rice1, e))["sellingPrice"]!.GetValue<decimal>());

        // Discounts apply to the customer's own base price (assigned list).
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/customers/{e}/price-list-assignments", new { priceListId = s.Wholesale }), HttpStatusCode.OK);
        Assert.Equal(105m, (await Resolve(client, s.Rice1, e))["sellingPrice"]!.GetValue<decimal>()); // 110 − 5

        // Validation: percentages between 0 and 100, positive amounts, no discount wiping out today's price.
        foreach (var bad in new object[]
        {
            new { customerTypeId = WholesaleType, productSkuId = s.Rice25, ruleType = "percentage_discount", value = 0, description = "x" },
            new { customerTypeId = WholesaleType, productSkuId = s.Rice25, ruleType = "percentage_discount", value = 100, description = "x" },
            new { customerTypeId = WholesaleType, productSkuId = s.Rice25, ruleType = "amount_discount", value = -5, description = "x" },
            new { customerTypeId = WholesaleType, productSkuId = s.Rice25, ruleType = "amount_discount", value = 2900, description = "x" },
            new { customerTypeId = WholesaleType, productSkuId = s.Rice25, ruleType = "markup", value = 5, description = "x" },
            new { customerTypeId = Guid.NewGuid(), productSkuId = s.Rice25, ruleType = "fixed_price", value = 5, description = "x" },
        })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(url, bad)).StatusCode);
        }

        var rules = await GetArrayAsync(client, $"{url}?customerTypeId={WholesaleType}");
        Assert.Equal(2, rules.Count);
        await ReadAsync(await client.PutAsJsonAsync($"{url}/{percent["customerTypeSkuPriceId"]}", new { ruleType = "percentage_discount", value = 12.5, effectiveFrom = Date(s.Today), description = "Wholesale 12.5%", reason = "Festival" }), HttpStatusCode.OK);
        Assert.Equal(2, (await GetAsync(client, $"/api/v1/customer-pricing/history?customerTypeId={WholesaleType}"))["items"]!.AsArray().Count(h => h!["ruleId"]!.GetValue<Guid>() == percent["customerTypeSkuPriceId"]!.GetValue<Guid>()));
    }

    [Fact]
    public async Task PriceListAssignmentsChangeAndFallBack()
    {
        var s = await SetupAsync("cp-assign");
        using var client = fixture.Client(s.Owner.Token);
        var d = await CreateCustomer(client, "Assigned Buyer", "9840000001", RetailType);
        var url = $"/api/v1/customers/{d}/price-list-assignments";

        var assigned = await ReadAsync(await client.PostAsJsonAsync(url, new { priceListId = s.Wholesale, reason = "Bulk buyer" }), HttpStatusCode.OK);
        Assert.Equal("WHOLESALE", assigned["currentAssignment"]!["priceListCode"]!.GetValue<string>());
        Assert.Equal(110m, (await Resolve(client, s.Rice1, d))["sellingPrice"]!.GetValue<decimal>());

        // The assigned list has no price for the bag: the shop default applies, with an explanation.
        var fallback = await Resolve(client, s.Rice25, d);
        Assert.Equal((2900m, "SHOP_DEFAULT_PRICE_LIST"), (fallback["sellingPrice"]!.GetValue<decimal>(), fallback["pricingSource"]!.GetValue<string>()));
        Assert.Contains(fallback["explanation"]!.AsArray(), e => e!.GetValue<string>().Contains("has no price", StringComparison.Ordinal));

        // Changing from a later date keeps the current list until then.
        var changed = await ReadAsync(await client.PostAsJsonAsync(url, new { priceListId = s.Distributor, effectiveFrom = Date(s.Today.AddDays(3)), reason = "Promoted" }), HttpStatusCode.OK);
        Assert.Equal(2, changed["assignments"]!.AsArray().Count);
        Assert.Equal(Date(s.Today.AddDays(2)), changed["assignments"]!.AsArray().Single(a => a!["priceListCode"]!.GetValue<string>() == "WHOLESALE")!["effectiveTo"]!.GetValue<string>());
        Assert.Equal(110m, (await Resolve(client, s.Rice1, d))["sellingPrice"]!.GetValue<decimal>());
        Assert.Equal(100m, (await Resolve(client, s.Rice1, d, date: s.Today.AddDays(3)))["sellingPrice"]!.GetValue<decimal>());

        // Removing returns the customer to the shop default.
        await ReadAsync(await client.PostAsJsonAsync($"{url}/remove", new { reason = "Back to retail" }), HttpStatusCode.OK);
        Assert.Equal(120m, (await Resolve(client, s.Rice1, d))["sellingPrice"]!.GetValue<decimal>());
        Assert.Equal(120m, (await Resolve(client, s.Rice1, d, date: s.Today.AddDays(5)))["sellingPrice"]!.GetValue<decimal>());
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"{url}/remove", new { reason = "again" })).StatusCode);
        var history = await GetAsync(client, $"/api/v1/customer-pricing/history?customerId={d}");
        Assert.Contains(history["items"]!.AsArray(), h => h!["ruleKind"]!.GetValue<string>() == "price_list_assignment" && h["action"]!.GetValue<string>() == "ended");

        // Only active lists of this shop, and only customers linked to this shop.
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync(url, new { priceListId = Guid.NewGuid() })).StatusCode);
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/price-lists/{s.Distributor}/activation", new { isActive = false }), HttpStatusCode.OK);
        Assert.Equal("price_list_inactive", (await ReadAsync(await client.PostAsJsonAsync(url, new { priceListId = s.Distributor }), HttpStatusCode.Conflict))["code"]!.GetValue<string>());
        var branch = await ReadAsync(await client.PostAsJsonAsync("/api/v1/shops", ShopTestData.Create(shopName: "Branch")), HttpStatusCode.Created);
        var session = await ReadAsync(await client.PostAsync($"/api/v1/shops/{branch["shopId"]}/select", null), HttpStatusCode.OK);
        using var branchClient = fixture.Client(session["accessToken"]!.GetValue<string>());
        var branchList = await ReadAsync(await branchClient.PostAsJsonAsync("/api/v1/price-lists", new { priceListName = "Branch Retail", priceListType = "retail", isDefault = true }), HttpStatusCode.Created);
        Assert.Equal("customer_not_in_shop", (await ReadAsync(await branchClient.PostAsJsonAsync(url, new { priceListId = branchList["priceListId"] }), HttpStatusCode.Conflict))["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task OneTimeOverridesNeverChangeStoredPrices()
    {
        var s = await SetupAsync("cp-override");
        using var client = fixture.Client(s.Owner.Token);
        var a = await CreateCustomer(client, "Override Buyer", "9850000001", RetailType);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/customers/{a}/sku-prices", new { productSkuId = s.Rice1, sellingPrice = 115, reason = "Loyal" }), HttpStatusCode.Created);
        var historyBefore = (await GetAsync(client, $"/api/v1/customer-pricing/history?customerId={a}"))["totalCount"]!.GetValue<int>();
        var skuHistoryBefore = (await GetAsync(client, $"/api/v1/pricing/history?productSkuId={s.Rice1}"))["totalCount"]!.GetValue<int>();

        var overridden = (await ReadAsync(await client.PostAsJsonAsync("/api/v1/pricing/resolve-customer-price", new
        {
            customerId = a,
            lines = new[] { new { productSkuId = s.Rice1, quantity = 2 } },
            @override = new { price = 99, reason = "Damaged packet" },
        }), HttpStatusCode.OK))[0]!;
        Assert.Equal((99m, "TRANSACTION_OVERRIDE"), (overridden["sellingPrice"]!.GetValue<decimal>(), overridden["pricingSource"]!.GetValue<string>()));
        Assert.Equal(115m, overridden["override"]!["originalPrice"]!.GetValue<decimal>());
        Assert.Equal("Damaged packet", overridden["override"]!["reason"]!.GetValue<string>());
        Assert.Equal(s.Owner.Owner.UserId, overridden["override"]!["userId"]!.GetValue<Guid>());
        Assert.NotNull(overridden["override"]!["appliedAt"]);
        Assert.Equal(198m, overridden["lineAmount"]!.GetValue<decimal>());

        // Nothing stored changed: the next resolution, the customer price, the price list and both histories.
        Assert.Equal(115m, (await Resolve(client, s.Rice1, a))["sellingPrice"]!.GetValue<decimal>());
        Assert.Equal(120m, (await Resolve(client, s.Rice1, null))["sellingPrice"]!.GetValue<decimal>());
        Assert.Equal(115m, (await GetArrayAsync(client, $"/api/v1/customers/{a}/sku-prices"))[0]!["sellingPrice"]!.GetValue<decimal>());
        Assert.Equal(historyBefore, (await GetAsync(client, $"/api/v1/customer-pricing/history?customerId={a}"))["totalCount"]!.GetValue<int>());
        Assert.Equal(skuHistoryBefore, (await GetAsync(client, $"/api/v1/pricing/history?productSkuId={s.Rice1}"))["totalCount"]!.GetValue<int>());

        // Overrides are one line, positive, with a reason, and need pricing.override.
        var twoLines = new { customerId = a, lines = new[] { new { productSkuId = s.Rice1 }, new { productSkuId = s.Rice25 } }, @override = new { price = 99, reason = "x" } };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/pricing/resolve-customer-price", twoLines)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/pricing/resolve-customer-price", new { lines = new[] { new { productSkuId = s.Rice1 } }, @override = new { price = -1, reason = "x" } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/pricing/resolve-customer-price", new { lines = new[] { new { productSkuId = s.Rice1 } }, @override = new { price = 50, reason = " " } })).StatusCode);
        var sales = await fixture.CreateUserAsync("sales");
        await fixture.AddMemberAsync(s.Owner.TenantId, sales.UserId, "sales_staff");
        using var salesClient = fixture.Client(fixture.Token(sales, s.Owner.TenantId, s.Owner.ShopId));
        Assert.Equal(HttpStatusCode.Forbidden, (await salesClient.PostAsJsonAsync("/api/v1/pricing/resolve-customer-price", new { customerId = a, lines = new[] { new { productSkuId = s.Rice1 } }, @override = new { price = 50, reason = "x" } })).StatusCode);
        Assert.Equal(115m, (await Resolve(salesClient, s.Rice1, a))["sellingPrice"]!.GetValue<decimal>()); // resolving needs only pricing.view
    }

    [Fact]
    public async Task MissingPricesAndUnknownInputsAreReportedNotGuessed()
    {
        var s = await SetupAsync("cp-missing");
        using var client = fixture.Client(s.Owner.Token);
        var a = await CreateCustomer(client, "Missing Buyer", "9860000001", RetailType);
        var results = await ReadAsync(await client.PostAsJsonAsync("/api/v1/pricing/resolve-customer-price", new
        {
            customerId = a,
            lines = new object[] { new { productSkuId = s.Sugar1 }, new { productSkuId = Guid.NewGuid() }, new { productSkuId = s.Rice1, quantity = 0 } },
        }), HttpStatusCode.OK);
        Assert.Equal(["missing_price", "sku_not_found", "invalid_quantity"], results.AsArray().Select(r => r!["status"]!.GetValue<string>()));
        Assert.All(results.AsArray(), r => Assert.Null(r!["sellingPrice"]));
        Assert.Equal("customer_not_found", (await Resolve(client, s.Rice1, Guid.NewGuid()))["status"]!.GetValue<string>());
        var notApplicable = (await ReadAsync(await client.PostAsJsonAsync("/api/v1/pricing/resolve-customer-price", new { customerId = a, priceListId = Guid.NewGuid(), lines = new[] { new { productSkuId = s.Rice1 } } }), HttpStatusCode.OK))[0]!;
        Assert.Equal("price_list_not_applicable", notApplicable["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task PermissionsSeparateViewingManagingAndAssigning()
    {
        var s = await SetupAsync("cp-perms");
        using var ownerClient = fixture.Client(s.Owner.Token);
        var a = await CreateCustomer(ownerClient, "Perm Buyer", "9870000001", RetailType);
        var sales = await fixture.CreateUserAsync("sales");
        var cashier = await fixture.CreateUserAsync("cashier");
        var manager = await fixture.CreateUserAsync("manager");
        await fixture.AddMemberAsync(s.Owner.TenantId, sales.UserId, "sales_staff");
        await fixture.AddMemberAsync(s.Owner.TenantId, cashier.UserId, "cashier");
        await fixture.AddMemberAsync(s.Owner.TenantId, manager.UserId, "shop_manager");
        var price = new { productSkuId = s.Rice1, sellingPrice = 115, reason = "x" };

        using var salesClient = fixture.Client(fixture.Token(sales, s.Owner.TenantId, s.Owner.ShopId));
        Assert.Equal(HttpStatusCode.Forbidden, (await salesClient.GetAsync($"/api/v1/customers/{a}/sku-prices")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await salesClient.PostAsJsonAsync($"/api/v1/customers/{a}/sku-prices", price)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await salesClient.PostAsJsonAsync("/api/v1/customer-type-prices", new { customerTypeId = RetailType, productSkuId = s.Rice1, ruleType = "fixed_price", value = 100, description = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await salesClient.PostAsJsonAsync($"/api/v1/customers/{a}/price-list-assignments", new { priceListId = s.Wholesale })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await salesClient.GetAsync($"/api/v1/customer-pricing/history?customerId={a}")).StatusCode);

        using var cashierClient = fixture.Client(fixture.Token(cashier, s.Owner.TenantId, s.Owner.ShopId));
        Assert.Equal(HttpStatusCode.Forbidden, (await cashierClient.PostAsJsonAsync("/api/v1/pricing/resolve-customer-price", new { customerId = a, lines = new[] { new { productSkuId = s.Rice1 } } })).StatusCode);

        using var managerClient = fixture.Client(fixture.Token(manager, s.Owner.TenantId, s.Owner.ShopId));
        Assert.Equal(HttpStatusCode.Created, (await managerClient.PostAsJsonAsync($"/api/v1/customers/{a}/sku-prices", price)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await managerClient.PostAsJsonAsync($"/api/v1/customers/{a}/price-list-assignments", new { priceListId = s.Wholesale })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await managerClient.GetAsync($"/api/v1/customer-pricing/history?customerId={a}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await managerClient.PostAsJsonAsync("/api/v1/pricing/resolve-customer-price", new { customerId = a, lines = new[] { new { productSkuId = s.Rice1 } }, @override = new { price = 100, reason = "Manager approval" } })).StatusCode);
    }

    [Fact]
    public async Task CustomerPricingIsIsolatedByShopAndBusiness()
    {
        var s = await SetupAsync("cp-isolation");
        using var client = fixture.Client(s.Owner.Token);
        var a = await CreateCustomer(client, "Two Shop Buyer", "9880000001", RetailType);
        var rule = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/customers/{a}/sku-prices", new { productSkuId = s.Rice1, sellingPrice = 115, reason = "Main shop deal" }), HttpStatusCode.Created);

        // In another shop the customer has no special price there, even once linked to it.
        var branch = await ReadAsync(await client.PostAsJsonAsync("/api/v1/shops", ShopTestData.Create(shopName: "Branch")), HttpStatusCode.Created);
        var session = await ReadAsync(await client.PostAsync($"/api/v1/shops/{branch["shopId"]}/select", null), HttpStatusCode.OK);
        using var branchClient = fixture.Client(session["accessToken"]!.GetValue<string>());
        await ReadAsync(await branchClient.PostAsync($"/api/v1/customers/{a}/link-current-shop", null), HttpStatusCode.OK);
        var branchList = await ReadAsync(await branchClient.PostAsJsonAsync("/api/v1/price-lists", new { priceListName = "Branch Retail", priceListType = "retail", isDefault = true }), HttpStatusCode.Created);
        await ReadAsync(await branchClient.PutAsJsonAsync($"/api/v1/price-lists/{branchList["priceListId"]}/items", new { productSkuId = s.Rice1, sellingPrice = 125 }), HttpStatusCode.OK);
        Assert.Equal((125m, "SHOP_DEFAULT_PRICE_LIST"), Price(await Resolve(branchClient, s.Rice1, a)));
        Assert.Empty(await GetArrayAsync(branchClient, $"/api/v1/customers/{a}/sku-prices"));
        Assert.Equal(HttpStatusCode.NotFound, (await branchClient.PutAsJsonAsync($"/api/v1/customer-sku-prices/{rule["customerSkuPriceId"]}", new { sellingPrice = 1, effectiveFrom = Date(s.Today), reason = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await branchClient.PostAsJsonAsync($"/api/v1/customers/{a}/price-list-assignments", new { priceListId = s.Wholesale })).StatusCode); // other shop's list

        // Another business sees nothing and cannot price this customer.
        var other = await fixture.OnboardAsync("cp-isolation-other");
        using var otherClient = fixture.Client(other.Token);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync($"/api/v1/customers/{a}/sku-prices")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.PutAsJsonAsync($"/api/v1/customer-sku-prices/{rule["customerSkuPriceId"]}/activation", new { isActive = false, reason = "x" })).StatusCode);
        Assert.Equal("customer_not_found", (await Resolve(otherClient, s.Rice1, a))["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task DatabaseEnforcesCustomerPricingIntegrity()
    {
        var s = await SetupAsync("cp-db");
        using var client = fixture.Client(s.Owner.Token);
        var a = await CreateCustomer(client, "Db Buyer", "9890000001", RetailType);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/customers/{a}/sku-prices", new { productSkuId = s.Rice1, sellingPrice = 115, reason = "Deal" }), HttpStatusCode.Created);
        await ReadAsync(await client.PostAsJsonAsync("/api/v1/customer-type-prices", new { customerTypeId = WholesaleType, productSkuId = s.Rice1, ruleType = "fixed_price", value = 108, description = "Wholesale" }), HttpStatusCode.Created);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/customers/{a}/price-list-assignments", new { priceListId = s.Wholesale }), HttpStatusCode.OK);
        var t = s.Owner.TenantId;
        var shop = s.Owner.ShopId;
        var today = s.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        async Task<string> Fails(string sql) => (await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(sql))).SqlState;

        // Overlapping rules cannot be stored, even directly.
        Assert.Equal(PostgresErrorCodes.ExclusionViolation, await Fails($"INSERT INTO customer_sku_prices(customer_sku_price_id,tenant_id,shop_id,customer_id,product_sku_id,selling_price,currency_code,effective_from,reason,is_active,created_at,updated_at) VALUES(gen_random_uuid(),'{t}','{shop}','{a}','{s.Rice1}',99,'INR','{today}','x',true,now(),now())"));
        Assert.Equal(PostgresErrorCodes.ExclusionViolation, await Fails($"INSERT INTO customer_type_sku_prices(customer_type_sku_price_id,tenant_id,shop_id,customer_type_id,product_sku_id,rule_type,fixed_price,currency_code,priority,effective_from,description,is_active,created_at,updated_at) VALUES(gen_random_uuid(),'{t}','{shop}','{WholesaleType}','{s.Rice1}','fixed_price',99,'INR',100,'{today}','x',true,now(),now())"));
        Assert.Equal(PostgresErrorCodes.ExclusionViolation, await Fails($"INSERT INTO customer_price_list_assignments(customer_price_list_assignment_id,tenant_id,shop_id,customer_id,price_list_id,effective_from,is_active,created_at,updated_at) VALUES(gen_random_uuid(),'{t}','{shop}','{a}','{s.Retail}','{today}',true,now(),now())"));
        // Invalid discounts and customers not linked to the shop are refused.
        Assert.Equal(PostgresErrorCodes.CheckViolation, await Fails($"INSERT INTO customer_type_sku_prices(customer_type_sku_price_id,tenant_id,shop_id,customer_type_id,product_sku_id,rule_type,discount_percent,currency_code,priority,effective_from,description,is_active,created_at,updated_at) VALUES(gen_random_uuid(),'{t}','{shop}','{RetailType}','{s.Rice1}','percentage_discount',150,'INR',100,'{today}','x',true,now(),now())"));
        var stranger = Guid.NewGuid();
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, await Fails($"INSERT INTO customer_sku_prices(customer_sku_price_id,tenant_id,shop_id,customer_id,product_sku_id,selling_price,currency_code,effective_from,reason,is_active,created_at,updated_at) VALUES(gen_random_uuid(),'{t}','{shop}','{stranger}','{s.Rice25}',99,'INR','{today}','x',true,now(),now())"));
        // History is append-only.
        Assert.Equal(PostgresErrorCodes.RestrictViolation, await Fails($"UPDATE customer_pricing_history SET reason = 'x' WHERE tenant_id = '{t}'"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, await Fails($"DELETE FROM customer_pricing_history WHERE tenant_id = '{t}'"));

        var other = await fixture.OnboardAsync("cp-db-other");
        await using var app = new NpgsqlConnection(ApiTestFixture.AppConnectionString);
        await app.OpenAsync();
        await using var tx = await app.BeginTransactionAsync();
        await new NpgsqlCommand($"SELECT set_config('app.current_tenant_id','{other.TenantId}',true)", app, tx).ExecuteNonQueryAsync();
        foreach (var table in new[] { "customer_sku_prices", "customer_type_sku_prices", "customer_price_list_assignments", "customer_pricing_history" })
        {
            Assert.Equal(0L, await new NpgsqlCommand($"SELECT count(*) FROM {table}", app, tx).ExecuteScalarAsync());
        }
    }

    private sealed record Setup(OnboardedOwner Owner, DateOnly Today, Guid Rice1, Guid Rice25, Guid Sugar1, Guid Retail, Guid Wholesale, Guid Distributor);

    /// <summary>
    /// Rice 1 kg (RICE-1KG) and 25 kg bag (RICE-25KG), Sugar 1 kg (SUGAR-1KG, unpriced).
    /// Retail (default): 120 / 2900. Wholesale: 110 (no bag price). Distributor: 100.
    /// </summary>
    private async Task<Setup> SetupAsync(string label)
    {
        var owner = await fixture.OnboardAsync(label);
        using var client = fixture.Client(owner.Token);
        var category = (await ReadAsync(await client.PostAsJsonAsync("/api/v1/product-categories", new { categoryName = "Grains" }), HttpStatusCode.Created))["productCategoryId"]!.GetValue<Guid>();
        var rice = await Product(client, "Rice", category);
        var sugar = await Product(client, "Sugar", category);
        var rice1 = await Sku(client, rice, Packet, 1, "RICE-1KG");
        var rice25 = await Sku(client, rice, Bag, 25, "RICE-25KG");
        var sugar1 = await Sku(client, sugar, Packet, 1, "SUGAR-1KG");
        var retail = await ReadAsync(await client.PostAsJsonAsync("/api/v1/price-lists", new { priceListName = "Retail", priceListType = "retail", isDefault = true }), HttpStatusCode.Created);
        var wholesale = await ReadAsync(await client.PostAsJsonAsync("/api/v1/price-lists", new { priceListName = "Wholesale", priceListType = "wholesale" }), HttpStatusCode.Created);
        var distributor = await ReadAsync(await client.PostAsJsonAsync("/api/v1/price-lists", new { priceListName = "Distributor", priceListType = "distributor" }), HttpStatusCode.Created);
        await SetPrice(client, retail, rice1, 120);
        await SetPrice(client, retail, rice25, 2900);
        await SetPrice(client, wholesale, rice1, 110);
        await SetPrice(client, distributor, rice1, 100);
        var today = DateOnly.Parse(retail["effectiveFrom"]!.GetValue<string>(), CultureInfo.InvariantCulture);
        return new Setup(owner, today, rice1, rice25, sugar1, Id(retail), Id(wholesale), Id(distributor));
    }

    private static async Task<Guid> CreateCustomer(HttpClient client, string name, string mobile, Guid type) =>
        (await ReadAsync(await client.PostAsJsonAsync("/api/v1/customers", new
        {
            customerName = name,
            mobileNumber = mobile,
            customerTypeId = type,
            billingAddressLine1 = "12 Market Road",
            city = "Pune",
            state = "Maharashtra",
            country = "India",
            pinCode = "411001",
        }), HttpStatusCode.Created))["customerId"]!.GetValue<Guid>();

    private static async Task<Guid> Product(HttpClient client, string name, Guid category) =>
        (await ReadAsync(await client.PostAsJsonAsync("/api/v1/products", new { productName = name, productCategoryId = category, baseUnitId = Kg }), HttpStatusCode.Created))["productId"]!.GetValue<Guid>();

    private static async Task<Guid> Sku(HttpClient client, Guid product, Guid sellingUnit, decimal kg, string code)
    {
        var packaging = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/products/{product}/packaging", new { packagingType = "fixed", sellingUnitId = sellingUnit, packQuantity = kg, packUnitId = Kg }), HttpStatusCode.Created);
        return (await ReadAsync(await client.PostAsJsonAsync($"/api/v1/products/{product}/skus", new { productPackagingOptionId = packaging["productPackagingOptionId"]!.GetValue<Guid>(), skuCode = code }), HttpStatusCode.Created))["productSkuId"]!.GetValue<Guid>();
    }

    private static async Task SetPrice(HttpClient client, JsonNode list, Guid sku, decimal price) =>
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/price-lists/{Id(list)}/items", new { productSkuId = sku, sellingPrice = price }), HttpStatusCode.OK);

    private static async Task<JsonNode> Resolve(HttpClient client, Guid sku, Guid? customer, decimal quantity = 1, DateOnly? date = null) =>
        (await ReadAsync(await client.PostAsJsonAsync("/api/v1/pricing/resolve-customer-price", new
        {
            customerId = customer,
            pricingDate = date is null ? null : Date(date.Value),
            lines = new[] { new { productSkuId = sku, quantity } },
        }), HttpStatusCode.OK))[0]!;

    private static (decimal, string) Price(JsonNode result) => (result["sellingPrice"]!.GetValue<decimal>(), result["pricingSource"]!.GetValue<string>());

    private static async Task<JsonNode?> ErrorsOf(Task<HttpResponseMessage> request, string field) =>
        (await ReadAsync(await request, HttpStatusCode.BadRequest))["errors"]![field];

    private static string Date(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static Guid Id(JsonNode list) => list["priceListId"]!.GetValue<Guid>();
}
