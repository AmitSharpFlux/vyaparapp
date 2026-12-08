#pragma warning disable CA1861 // inline request payloads in tests
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using static Vyapar.Infrastructure.IntegrationTests.ApiJson;

namespace Vyapar.Infrastructure.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public sealed class OrderManagementApiTests(ApiTestFixture fixture)
{
    private static readonly Guid Kg = Guid.Parse("00000000-0000-0000-0000-000000003001");
    private static readonly Guid Packet = Guid.Parse("00000000-0000-0000-0000-000000003008");

    [Fact]
    public async Task OrderUsesCustomerPricingAndGstSnapshotsAndRequiresConfirmation()
    {
        var owner = await fixture.OnboardAsync("order-flow");
        using var client = fixture.Client(owner.Token);

        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/shops/{owner.ShopId}/settings", Settings()), HttpStatusCode.OK);
        var customer = await ReadAsync(await client.PostAsJsonAsync("/api/v1/customers", new
        {
            customerName = "Order Customer",
            mobileNumber = "+919876500001",
            customerTypeId = Guid.Parse("00000000-0000-0000-0000-000000002001"),
            billingAddressLine1 = "12 Market Road",
            city = "Pune",
            state = "Maharashtra",
            country = "India",
            pinCode = "411001",
        }), HttpStatusCode.Created);

        var category = await ReadAsync(await client.PostAsJsonAsync("/api/v1/product-categories", new { categoryName = "Order Rice" }), HttpStatusCode.Created);
        var product = await ReadAsync(await client.PostAsJsonAsync("/api/v1/products", new
        {
            productName = "Order Rice",
            productCategoryId = category["productCategoryId"]!.GetValue<Guid>(),
            baseUnitId = Kg,
        }), HttpStatusCode.Created);
        var packaging = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/products/{product["productId"]}/packaging", new
        {
            packagingType = "fixed",
            sellingUnitId = Packet,
            packQuantity = 1m,
            packUnitId = Kg,
        }), HttpStatusCode.Created);
        var sku = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/products/{product["productId"]}/skus", new
        {
            productPackagingOptionId = packaging["productPackagingOptionId"]!.GetValue<Guid>(),
            skuCode = "ORDER-RICE-1KG",
        }), HttpStatusCode.Created);
        var skuId = sku["productSkuId"]!.GetValue<Guid>();

        var rate = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/shops/{owner.ShopId}/gst/rates", new
        {
            rateCode = "ORDER5",
            rateName = "Order test rate",
            ratePercentage = 5m,
            effectiveFrom = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1),
            effectiveTo = (DateOnly?)null,
        }), HttpStatusCode.Created);
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/shops/{owner.ShopId}/gst/products/{product["productId"]}/configurations", new
        {
            productSkuId = skuId,
            gstTaxRateId = rate["gstTaxRateId"]!.GetValue<Guid>(),
            isTaxExempt = false,
            hsnSacCode = "100630",
        }), HttpStatusCode.OK);

        var priceList = await ReadAsync(await client.PostAsJsonAsync("/api/v1/price-lists", new
        {
            priceListName = "Order retail",
            priceListType = "retail",
            isDefault = true,
        }), HttpStatusCode.Created);
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/price-lists/{priceList["priceListId"]}/items", new
        {
            productSkuId = skuId,
            sellingPrice = 100m,
        }), HttpStatusCode.OK);

        var order = await ReadAsync(await client.PostAsJsonAsync("/api/v1/orders", new
        {
            customerId = customer["customerId"]!.GetValue<Guid>(),
            fulfillmentType = "collection",
            placeOfSupplyState = "Maharashtra",
            items = new[] { new { productSkuId = skuId, quantity = 2m } },
            note = "Please pack carefully",
        }), HttpStatusCode.Created);
        var orderId = order["orderId"]!.GetValue<Guid>();
        Assert.Equal("draft", order["status"]!.GetValue<string>());
        Assert.Equal(200m, order["subtotal"]!.GetValue<decimal>());
        Assert.Equal(200m, order["grandTotal"]!.GetValue<decimal>());
        Assert.Equal(9.52m, order["taxAmount"]!.GetValue<decimal>());
        Assert.Equal("ORDER-RICE-1KG", order["items"]![0]!["skuCode"]!.GetValue<string>());
        Assert.Equal(5m, order["items"]![0]!["gstRate"]!.GetValue<decimal>());
        Assert.Equal(9.52m, order["items"]![0]!["taxAmount"]!.GetValue<decimal>());
        Assert.NotNull(order["items"]![0]!["taxSnapshot"]);

        var submitted = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{orderId}/submit", new { remark = "Ready for review" }), HttpStatusCode.OK);
        Assert.Equal("pending_confirmation", submitted["status"]!.GetValue<string>());
        var confirmed = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{orderId}/confirm", new { remark = "Verified" }), HttpStatusCode.OK);
        Assert.Equal("confirmed", confirmed["status"]!.GetValue<string>());
        Assert.NotNull(confirmed["pricesLockedAt"]);
        Assert.Equal(9.52m, confirmed["items"]![0]!["taxAmount"]!.GetValue<decimal>());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/v1/orders/{orderId}", new
        {
            customerId = customer["customerId"]!.GetValue<Guid>(),
            fulfillmentType = "collection",
            placeOfSupplyState = "Maharashtra",
            items = new[] { new { productSkuId = skuId, quantity = 3m } },
        })).StatusCode);

        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/shops/{owner.ShopId}/settings", Settings(allowPartialFulfillment: true)), HttpStatusCode.OK);
        var bulkDraft = await ReadAsync(await client.PostAsJsonAsync("/api/v1/bulk-orders", new
        {
            customerId = customer["customerId"]!.GetValue<Guid>(),
            fulfillmentType = "collection",
            placeOfSupplyState = "Maharashtra",
            items = new[] { new { productSkuId = skuId, quantity = 10m } },
            note = "Bulk order",
        }), HttpStatusCode.Created);
        var bulkOrderId = bulkDraft["order"]!["orderId"]!.GetValue<Guid>();
        Assert.True(bulkDraft["order"]!["isBulkOrder"]!.GetValue<bool>());
        var bulkItemId = bulkDraft["order"]!["items"]![0]!["orderItemId"]!.GetValue<Guid>();
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{bulkOrderId}/submit", new { remark = "Submit bulk order" }), HttpStatusCode.OK);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{bulkOrderId}/confirm", new { remark = "Confirm bulk order" }), HttpStatusCode.OK);

        var amendment = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/bulk-orders/{bulkOrderId}/amendments", new
        {
            reason = "Agreed quantity and price changed",
            items = new[] { new { orderItemId = bulkItemId, requestedQuantity = 12m, requestedUnitPrice = 90m } },
        }), HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(
            $"/api/v1/orders/{bulkOrderId}/status/completed", new { remark = "Cannot skip fulfillment" })).StatusCode);
        var amendmentId = amendment["bulkOrderAmendmentId"]!.GetValue<Guid>();
        var approvedAmendment = await ReadAsync(await client.PostAsJsonAsync(
            $"/api/v1/bulk-orders/{bulkOrderId}/amendments/{amendmentId}/approve", new { remark = "Approved by owner" }), HttpStatusCode.OK);
        Assert.Equal(10m, approvedAmendment["items"]![0]!["previousSnapshot"]!["quantity"]!.GetValue<decimal>());
        Assert.Equal(12m, approvedAmendment["items"]![0]!["approvedSnapshot"]!["quantity"]!.GetValue<decimal>());
        Assert.Equal(5m, approvedAmendment["items"]![0]!["approvedSnapshot"]!["taxSnapshot"]!["gstRate"]!.GetValue<decimal>());
        var amendedBulkOrder = await ReadAsync(await client.GetAsync($"/api/v1/bulk-orders/{bulkOrderId}"), HttpStatusCode.OK);
        Assert.Equal(amendedBulkOrder["order"]!["items"]![0]!["cgstAmount"]!.GetValue<decimal>(), amendedBulkOrder["order"]!["cgstAmount"]!.GetValue<decimal>());
        Assert.Equal(amendedBulkOrder["order"]!["items"]![0]!["sgstAmount"]!.GetValue<decimal>(), amendedBulkOrder["order"]!["sgstAmount"]!.GetValue<decimal>());
        Assert.Equal(amendedBulkOrder["order"]!["items"]![0]!["taxAmount"]!.GetValue<decimal>(), amendedBulkOrder["order"]!["taxAmount"]!.GetValue<decimal>());
        var rejectedRequest = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/bulk-orders/{bulkOrderId}/amendments", new
        {
            reason = "Follow-up change",
            items = new[] { new { orderItemId = bulkItemId, requestedQuantity = 11m } },
        }), HttpStatusCode.OK);
        var rejectedAmendment = await ReadAsync(await client.PostAsJsonAsync(
            $"/api/v1/bulk-orders/{bulkOrderId}/amendments/{rejectedRequest["bulkOrderAmendmentId"]!.GetValue<Guid>()}/reject",
            new { reason = "Not accepted" }), HttpStatusCode.OK);
        Assert.Equal("rejected", rejectedAmendment["status"]!.GetValue<string>());

        var fulfillDate = DateOnly.FromDateTime(DateTime.UtcNow);
        var fulfillment = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/bulk-orders/{bulkOrderId}/fulfillments", new
        {
            scheduledDate = fulfillDate,
            fulfillmentType = "collection",
            items = new[] { new { orderItemId = bulkItemId, plannedQuantity = 2m } },
        }), HttpStatusCode.OK);
        var fulfillmentId = fulfillment["orderFulfillmentId"]!.GetValue<Guid>();
        await ReadAsync(await client.PutAsJsonAsync(
            $"/api/v1/bulk-orders/{bulkOrderId}/fulfillments/{fulfillmentId}",
            new
            {
                scheduledDate = fulfillDate,
                notes = "Updated plan",
                items = new[] { new { orderItemId = bulkItemId, plannedQuantity = 7m } },
            }), HttpStatusCode.OK);
        var concurrentSchedules = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            client.PostAsJsonAsync($"/api/v1/bulk-orders/{bulkOrderId}/fulfillments", new
            {
                scheduledDate = fulfillDate,
                fulfillmentType = "collection",
                items = new[] { new { orderItemId = bulkItemId, plannedQuantity = 3m } },
            })));
        var successfulSchedule = Assert.Single(concurrentSchedules, x => x.StatusCode == HttpStatusCode.OK);
        Assert.Single(concurrentSchedules, x => x.StatusCode == HttpStatusCode.Conflict);
        var concurrentFulfillment = await ReadAsync(successfulSchedule, HttpStatusCode.OK);
        foreach (var response in concurrentSchedules.Where(x => x != successfulSchedule))
            response.Dispose();
        Assert.Equal(90m, fulfillment["items"]![0]!["unitPrice"]!.GetValue<decimal>());
        var concurrentFulfillmentId = concurrentFulfillment["orderFulfillmentId"]!.GetValue<Guid>();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(
            $"/api/v1/bulk-orders/{bulkOrderId}/fulfillments",
            new
            {
                fulfillmentType = "collection",
                items = new[] { new { orderItemId = bulkItemId, plannedQuantity = 3m } },
            })).StatusCode);

        await ReadAsync(await client.PostAsJsonAsync(
            $"/api/v1/bulk-orders/{bulkOrderId}/fulfillments/{fulfillmentId}/record",
            new
            {
                fulfilledDate = fulfillDate,
                items = new[] { new { orderItemId = bulkItemId, fulfilledQuantity = 7m } },
            }), HttpStatusCode.OK);
        await ReadAsync(await client.PostAsJsonAsync(
            $"/api/v1/bulk-orders/{bulkOrderId}/fulfillments/{concurrentFulfillmentId}/record",
            new
            {
                fulfilledDate = fulfillDate,
                items = new[] { new { orderItemId = bulkItemId, fulfilledQuantity = 3m } },
            }), HttpStatusCode.OK);
        var lastFulfillment = await ReadAsync(await client.PostAsJsonAsync(
            $"/api/v1/bulk-orders/{bulkOrderId}/fulfillments", new
            {
                fulfillmentType = "collection",
                items = new[] { new { orderItemId = bulkItemId, plannedQuantity = 2m } },
            }), HttpStatusCode.OK);
        await ReadAsync(await client.PostAsJsonAsync(
            $"/api/v1/bulk-orders/{bulkOrderId}/fulfillments/{lastFulfillment["orderFulfillmentId"]!.GetValue<Guid>()}/record",
            new
            {
                fulfilledDate = fulfillDate,
                items = new[] { new { orderItemId = bulkItemId, fulfilledQuantity = 2m } },
            }), HttpStatusCode.OK);
        var completedBulkOrder = await ReadAsync(await client.GetAsync($"/api/v1/bulk-orders/{bulkOrderId}"), HttpStatusCode.OK);
        Assert.Equal("completed", completedBulkOrder["order"]!["status"]!.GetValue<string>());
        Assert.Equal(12m, completedBulkOrder["items"]![0]!["fulfilledQuantity"]!.GetValue<decimal>());
        await ReadAsync(await client.PostAsJsonAsync(
            $"/api/v1/bulk-orders/{bulkOrderId}/fulfillments/{fulfillmentId}/cancel",
            new { reason = "Customer cancelled this collection" }), HttpStatusCode.OK);
        var reopenedProgress = await ReadAsync(await client.GetAsync($"/api/v1/bulk-orders/{bulkOrderId}/remaining"), HttpStatusCode.OK);
        Assert.Equal(5m, reopenedProgress[0]!["fulfilledQuantity"]!.GetValue<decimal>());
        Assert.Equal(7m, reopenedProgress[0]!["remainingQuantity"]!.GetValue<decimal>());
        var closedOrder = await ReadAsync(await client.PostAsJsonAsync(
            $"/api/v1/bulk-orders/{bulkOrderId}/close-remaining",
            new { reason = "Customer waived remaining quantity" }), HttpStatusCode.OK);
        Assert.True(closedOrder["remainingClosed"]!.GetValue<bool>());

        var secondaryShop = await ReadAsync(await client.PostAsJsonAsync(
            "/api/v1/shops", ShopTestData.Create(shopName: "Order Secondary Shop", mobile: "9876543202")), HttpStatusCode.Created);
        using var secondaryShopClient = fixture.Client(fixture.Token(
            owner.Owner, owner.TenantId, secondaryShop["shopId"]!.GetValue<Guid>()));
        Assert.Equal(HttpStatusCode.NotFound, (await secondaryShopClient.GetAsync($"/api/v1/bulk-orders/{bulkOrderId}")).StatusCode);

        var history = await GetArrayAsync(client, $"/api/v1/orders/{orderId}/status-history");
        Assert.Equal(["draft", "pending_confirmation", "confirmed"], history.Select(x => x!["newStatus"]!.GetValue<string>()));

        var concurrentOrders = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
            await ReadAsync(await client.PostAsJsonAsync("/api/v1/orders", new
            {
                customerId = customer["customerId"]!.GetValue<Guid>(),
                fulfillmentType = "collection",
                placeOfSupplyState = "Maharashtra",
                items = new[] { new { productSkuId = skuId, quantity = 1m } },
            }), HttpStatusCode.Created)));
        Assert.Equal(8, concurrentOrders.Select(x => x["orderNumber"]!.GetValue<string>()).Distinct(StringComparer.Ordinal).Count());

        var otherTenant = await fixture.OnboardAsync("order-other-tenant");
        using var otherClient = fixture.Client(otherTenant.Token);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync($"/api/v1/orders/{orderId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync($"/api/v1/bulk-orders/{bulkOrderId}")).StatusCode);
    }

    private static object Settings(bool allowPartialFulfillment = false) => new
    {
        general = new { displayName = "Order Test Shop", defaultLanguage = "en", timeZone = "Asia/Kolkata", dateFormat = "dd-MM-yyyy", currencyCode = "INR" },
        billing = new { invoicePrefix = "INV/", nextInvoiceNumber = 1, invoiceFooterText = "", showLogoOnInvoice = false, defaultPaymentTermsDays = 0 },
        tax = new { gstEnabled = true, gstCalculationMode = "inclusive", businessGstin = "27AAPFU0939F1ZV" },
        orders = new { orderNumberPrefix = "TST-", priceLockMode = "at_confirmation", requireOwnerConfirmation = true, allowPartialFulfillment },
        inventory = new { inventoryEnabled = false, allowNegativeStock = false },
    };
}
#pragma warning restore CA1861
