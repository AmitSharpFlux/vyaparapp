#pragma warning disable CA1861 // inline request payloads in tests
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Vyapar.Application.Inventory;
using Vyapar.Infrastructure.Configuration;
using Vyapar.Infrastructure.Persistence.Repositories.Inventory;
using Vyapar.Infrastructure.Outbox;
using Vyapar.Infrastructure.Persistence;
using static Vyapar.Infrastructure.IntegrationTests.ApiJson;

namespace Vyapar.Infrastructure.IntegrationTests;

/// <summary>
/// Prompt 20 end-to-end business workflows, each driven only through the public API (plus the worker's outbox
/// dispatcher), the way a shop would use the system:
/// A normal order, B bulk order, C returns, D inventory, E multi-tenant onboarding and isolation, F notifications.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class EndToEndWorkflowTests(ApiTestFixture fixture)
{
    private const string StaffPassword = "Staff-Password-42!";
    private static readonly Guid Kg = Guid.Parse("00000000-0000-0000-0000-000000003001");
    private static readonly Guid Packet = Guid.Parse("00000000-0000-0000-0000-000000003008");
    private static readonly Guid RetailType = Guid.Parse("00000000-0000-0000-0000-000000002001");

    /// <summary>Workflows A (normal order), C (return), D (inventory) and F (notifications) in one shop's day.</summary>
    [Fact]
    public async Task NormalOrderToPaymentThenReturnWithStockAndNotificationsEndToEnd()
    {
        var s = await SetupAsync(await fixture.OnboardAsync("e2e-normal"), inventory: true);
        using var owner = fixture.Client(s.Owner.Token);
        var (salesToken, salesId) = await AddStaffAsync(owner, s.Owner, "sales_staff", "sales");
        var (cashierToken, _) = await AddStaffAsync(owner, s.Owner, "cashier", "cashier");
        using var sales = fixture.Client(salesToken);
        using var cashier = fixture.Client(cashierToken);

        // F setup: the owner's phone is registered for push, and payment e-mails are switched on.
        var pushToken = "e2e-owner-device-" + Guid.NewGuid().ToString("N");
        await ReadAsync(await owner.PostAsJsonAsync("/api/v1/notifications/push-subscriptions", new { token = pushToken }), HttpStatusCode.OK);
        await ReadAsync(await owner.PutAsJsonAsync("/api/v1/notifications/preferences", new
        {
            items = new[] { new { category = "payment_received", inAppEnabled = true, emailEnabled = true } },
        }), HttpStatusCode.OK);

        // D: opening stock, then a purchase.
        await ReadAsync(await owner.PostAsJsonAsync("/api/v1/inventory/stock-in", new
        {
            warehouseId = s.WarehouseId, transactionType = "opening_stock", referenceNumber = "OPEN-1",
            items = new[] { new { productSkuId = s.SkuId, quantity = 20m, unitCost = 40m } },
        }), HttpStatusCode.Created);
        await ReadAsync(await owner.PostAsJsonAsync("/api/v1/inventory/stock-in", new
        {
            warehouseId = s.WarehouseId, referenceNumber = "PO-77",
            items = new[] { new { productSkuId = s.SkuId, quantity = 5m, unitCost = 42m } },
        }), HttpStatusCode.Created);
        Assert.Equal(25m, (await Stock(owner, s.SkuId))["onHandQuantity"]!.GetValue<decimal>());

        // A: sales staff picks the customer and product; price and GST come from the shop's price list and rate.
        var order = await ReadAsync(await sales.PostAsJsonAsync("/api/v1/orders", new
        {
            customerId = s.CustomerId, fulfillmentType = "collection", placeOfSupplyState = "Maharashtra",
            items = new[] { new { productSkuId = s.SkuId, quantity = 4m } },
        }), HttpStatusCode.Created);
        var orderId = Id(order, "orderId");
        var line = order["items"]![0]!;
        Assert.Equal(100m, line["unitPrice"]!.GetValue<decimal>());
        Assert.Equal(400m, line["taxableAmount"]!.GetValue<decimal>());
        Assert.Equal(10m, line["cgstAmount"]!.GetValue<decimal>());
        Assert.Equal(10m, line["sgstAmount"]!.GetValue<decimal>());
        Assert.Equal(0m, line["igstAmount"]!.GetValue<decimal>());
        Assert.Equal(420m, order["grandTotal"]!.GetValue<decimal>());
        await ReadAsync(await sales.PostAsJsonAsync($"/api/v1/orders/{orderId}/submit", new { }), HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsJsonAsync($"/api/v1/orders/{orderId}/confirm", new { remark = "x" })).StatusCode);
        await ReadAsync(await owner.PostAsJsonAsync($"/api/v1/orders/{orderId}/confirm", new { remark = "OK" }), HttpStatusCode.OK);

        // D: confirmation reserves, collection deducts.
        var stock = await Stock(owner, s.SkuId);
        Assert.Equal(4m, stock["reservedQuantity"]!.GetValue<decimal>());
        Assert.Equal(21m, stock["availableQuantity"]!.GetValue<decimal>());
        foreach (var status in new[] { "processing", "ready_for_collection", "completed" })
            await ReadAsync(await owner.PutAsync($"/api/v1/orders/{orderId}/status/{status}", JsonContent.Create(new { })), HttpStatusCode.OK);
        stock = await Stock(owner, s.SkuId);
        Assert.Equal(21m, stock["onHandQuantity"]!.GetValue<decimal>());
        Assert.Equal(0m, stock["reservedQuantity"]!.GetValue<decimal>());

        // A: invoice and payment (recorded by the cashier).
        var invoice = await ReadAsync(await owner.PostAsJsonAsync($"/api/v1/orders/{orderId}/invoices", new { }), HttpStatusCode.Created);
        var invoiceId = Id(invoice, "invoiceId");
        Assert.Equal(420m, invoice["grandTotal"]!.GetValue<decimal>());
        var cash = await MethodAsync(cashier, "cash");
        var payment = await ReadAsync(await cashier.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/payments", new { paymentMethodId = cash, amount = 420m }), HttpStatusCode.Created);
        var paid = await GetAsync(owner, $"/api/v1/invoices/{invoiceId}");
        Assert.Equal("paid", paid["paymentStatus"]!.GetValue<string>());
        Assert.Equal(0m, paid["outstandingAmount"]!.GetValue<decimal>());
        Assert.Equal("paid", (await GetAsync(owner, $"/api/v1/orders/{orderId}"))["paymentStatus"]!.GetValue<string>());

        // F: outbox → worker → in-app, e-mail and push.
        await DispatchAsync();
        var ownerInbox = (await GetAsync(owner, "/api/v1/notifications?pageSize=50"))["items"]!.AsArray();
        var paymentNote = ownerInbox.Single(n => n!["category"]!.GetValue<string>() == "payment_received")!;
        Assert.Contains("420", paymentNote["body"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains(fixture.Push.Sent, p => p.Token == pushToken && p.Category == "payment_received");
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM email_messages WHERE category = 'payment_received' AND recipient_email = '{s.Owner.Owner.Email}'"));
        var salesInbox = (await GetAsync(sales, "/api/v1/notifications?pageSize=50"))["items"]!.AsArray();
        Assert.Contains(salesInbox, n => n!["category"]!.GetValue<string>() == "order_status" && n["link"]!.GetValue<string>() == $"/orders/{orderId}");
        // The cashier caused the payment and is not told about it.
        var cashierInbox = (await GetAsync(cashier, "/api/v1/notifications?pageSize=50"))["items"]!.AsArray();
        Assert.DoesNotContain(cashierInbox, n => n!["category"]!.GetValue<string>() == "payment_received");
        Assert.Equal(Id(payment, "paymentId"), Guid.Parse(paymentNote["link"]!.GetValue<string>().Split('/')[^1]));

        // C: the sales staff raises a return of one packet; the owner approves, refunds and settles stock.
        var created = await ReadAsync(await sales.PostAsJsonAsync("/api/v1/returns", new
        {
            invoiceId, reasonCode = "damaged", remarks = "Pack torn", submit = true,
            items = new[] { new { invoiceItemId = Id(invoice["items"]![0]!, "invoiceItemId"), quantity = 1m, condition = "good" } },
        }), HttpStatusCode.Created);
        var returnId = Id(created, "salesReturnId");
        Assert.Equal(105m, created["totalAmount"]!.GetValue<decimal>());
        Assert.Equal(HttpStatusCode.Forbidden, (await sales.PostAsJsonAsync($"/api/v1/returns/{returnId}/approve", new { })).StatusCode);
        await ReadAsync(await owner.PostAsJsonAsync($"/api/v1/returns/{returnId}/approve", new { remark = "Checked" }), HttpStatusCode.OK);
        var refunded = await ReadAsync(await owner.PostAsJsonAsync($"/api/v1/returns/{returnId}/refunds", new { amount = 105m, paymentMethodId = cash, remarks = "Cash back" }), HttpStatusCode.OK);
        Assert.Equal(105m, refunded["resolvedAmount"]!.GetValue<decimal>());
        var creditNote = await GetAsync(owner, $"/api/v1/returns/{returnId}/credit-note");
        Assert.Equal(105m, creditNote["totalAmount"]!.GetValue<decimal>());
        Assert.Equal(invoiceId, Id(creditNote, "invoiceId"));
        await ReadAsync(await owner.PostAsJsonAsync($"/api/v1/returns/{returnId}/stock-dispositions", new
        {
            items = new[] { new { salesReturnItemId = Id(created["items"]![0]!, "salesReturnItemId"), condition = "good", quantity = 1m } },
        }), HttpStatusCode.OK);
        var completed = await ReadAsync(await owner.PostAsJsonAsync($"/api/v1/returns/{returnId}/complete", new { }), HttpStatusCode.OK);
        Assert.Equal("completed", completed["status"]!.GetValue<string>());

        // D: the good packet is back on the shelf; the ledger tells the whole story.
        Assert.Equal(22m, (await Stock(owner, s.SkuId))["onHandQuantity"]!.GetValue<decimal>());
        var ledger = (await GetAsync(owner, $"/api/v1/inventory/transactions?productSkuId={s.SkuId}&pageSize=50"))["items"]!.AsArray()
            .Select(x => x!["transactionType"]!.GetValue<string>()).ToHashSet();
        Assert.Superset(new HashSet<string> { "opening_stock", "reservation", "reservation_release", "sales_out" }, ledger);
        Assert.Contains(ledger, t => t.Contains("return", StringComparison.Ordinal));

        // F: the person who raised the return hears about the decision.
        await DispatchAsync();
        salesInbox = (await GetAsync(sales, "/api/v1/notifications?pageSize=50"))["items"]!.AsArray();
        Assert.Contains(salesInbox, n => n!["category"]!.GetValue<string>() == "return_decision" && n["link"]!.GetValue<string>() == $"/returns/{returnId}");
        Assert.True(Id(salesInbox[0]!, "notificationId") != Guid.Empty && salesId != Guid.Empty);
    }

    /// <summary>Workflow B: bulk order with a locked price, partial collection, remaining tracking, final fulfillment and invoices.</summary>
    [Fact]
    public async Task BulkOrderWithLockedPricePartialCollectionAndFinalInvoice()
    {
        var s = await SetupAsync(await fixture.OnboardAsync("e2e-bulk"), inventory: false, partialFulfillment: true);
        using var owner = fixture.Client(s.Owner.Token);
        var draft = await ReadAsync(await owner.PostAsJsonAsync("/api/v1/bulk-orders", new
        {
            customerId = s.CustomerId, fulfillmentType = "collection", placeOfSupplyState = "Maharashtra",
            items = new[] { new { productSkuId = s.SkuId, quantity = 10m } }, note = "Wedding order",
        }), HttpStatusCode.Created);
        var orderId = Id(draft["order"]!, "orderId");
        var itemId = Id(draft["order"]!["items"]![0]!, "orderItemId");
        await ReadAsync(await owner.PostAsJsonAsync($"/api/v1/orders/{orderId}/submit", new { }), HttpStatusCode.OK);
        var confirmed = await ReadAsync(await owner.PostAsJsonAsync($"/api/v1/orders/{orderId}/confirm", new { remark = "Price agreed" }), HttpStatusCode.OK);
        Assert.Equal(100m, confirmed["items"]![0]!["unitPrice"]!.GetValue<decimal>());

        // The price list changes after confirmation: the agreed price stays.
        await ReadAsync(await owner.PutAsJsonAsync($"/api/v1/price-lists/{s.PriceListId}/items", new { productSkuId = s.SkuId, sellingPrice = 150m, reason = "Supplier rise" }), HttpStatusCode.OK);

        // Partial collection of 4: 6 remain.
        await FulfillAsync(owner, orderId, itemId, 4m);
        var remaining = (await GetAsync(owner, $"/api/v1/bulk-orders/{orderId}/remaining")).AsArray();
        Assert.Equal(6m, remaining[0]!["remainingQuantity"]!.GetValue<decimal>());
        var first = await ReadAsync(await owner.PostAsJsonAsync($"/api/v1/bulk-orders/{orderId}/invoices", new { }), HttpStatusCode.Created);
        Assert.Equal(420m, first["grandTotal"]!.GetValue<decimal>()); // 4 × 100 + 5% GST, not the new 150

        // Final collection of the remaining 6.
        await FulfillAsync(owner, orderId, itemId, 6m);
        remaining = (await GetAsync(owner, $"/api/v1/bulk-orders/{orderId}/remaining")).AsArray();
        Assert.Equal(0m, remaining[0]!["remainingQuantity"]!.GetValue<decimal>());
        var final = await ReadAsync(await owner.PostAsJsonAsync($"/api/v1/bulk-orders/{orderId}/invoices", new { }), HttpStatusCode.Created);
        Assert.Equal(630m, final["grandTotal"]!.GetValue<decimal>());
        var orderAfter = await GetAsync(owner, $"/api/v1/orders/{orderId}");
        Assert.Equal("completed", orderAfter["status"]!.GetValue<string>());
        Assert.Equal(1050m, (await GetArrayAsync(owner, $"/api/v1/orders/{orderId}/invoices")).Sum(x => x!["grandTotal"]!.GetValue<decimal>()));
        Assert.Equal("nothing_to_invoice", (await ReadAsync(await owner.PostAsJsonAsync($"/api/v1/bulk-orders/{orderId}/invoices", new { }), HttpStatusCode.Conflict))["code"]!.GetValue<string>());
    }

    /// <summary>Workflow E: sign-up, business and shop creation, staff invitation, role change and data isolation.</summary>
    [Fact]
    public async Task NewBusinessesSignUpInviteStaffAndNeverSeeEachOthersData()
    {
        using var anonymous = fixture.Client();
        var a = await SignUpBusinessAsync(anonymous, "alpha");
        var b = await SignUpBusinessAsync(anonymous, "beta");

        // A second shop for business A.
        using var ownerA = fixture.Client(a.Token);
        var shop2 = await ReadAsync(await ownerA.PostAsJsonAsync("/api/v1/shops", ShopTestData.Create(shopName: "Alpha Branch", gstin: null, pan: null)), HttpStatusCode.Created);
        Assert.NotEqual(a.ShopId, Id(shop2, "shopId"));

        // Business A sells, bills and stocks.
        var sa = await SetupAsync(a, inventory: true);
        await ReadAsync(await ownerA.PostAsJsonAsync("/api/v1/inventory/stock-in", new
        {
            warehouseId = sa.WarehouseId, items = new[] { new { productSkuId = sa.SkuId, quantity = 10m, unitCost = 40m } },
        }), HttpStatusCode.Created);
        var orderId = Id(await ReadAsync(await ownerA.PostAsJsonAsync("/api/v1/orders", new
        {
            customerId = sa.CustomerId, fulfillmentType = "collection", placeOfSupplyState = "Maharashtra",
            items = new[] { new { productSkuId = sa.SkuId, quantity = 2m } },
        }), HttpStatusCode.Created), "orderId");
        await ReadAsync(await ownerA.PostAsJsonAsync($"/api/v1/orders/{orderId}/submit", new { }), HttpStatusCode.OK);
        await ReadAsync(await ownerA.PostAsJsonAsync($"/api/v1/orders/{orderId}/confirm", new { remark = "OK" }), HttpStatusCode.OK);
        var invoiceId = Id(await ReadAsync(await ownerA.PostAsJsonAsync($"/api/v1/orders/{orderId}/invoices", new { }), HttpStatusCode.Created), "invoiceId");
        var paymentId = Id(await ReadAsync(await ownerA.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/payments",
            new { paymentMethodId = await MethodAsync(ownerA, "cash"), amount = 50m }), HttpStatusCode.Created), "paymentId");

        // Business A invites B's owner as sales staff and later promotes them.
        var roles = await GetArrayAsync(ownerA, "/api/v1/staff/roles");
        var invited = await ReadAsync(await ownerA.PostAsJsonAsync("/api/v1/staff", new { email = b.Email, fullName = "Ignored", roleId = Role(roles, "sales_staff") }), HttpStatusCode.Created);
        Assert.Equal(b.UserId, Id(invited, "userId"));
        var bInA = await SelectTenantAsync(b.Email, a.TenantId);
        using (var staff = fixture.Client(bInA))
        {
            Assert.DoesNotContain("payments.record", (await GetArrayAsync(staff, "/api/v1/auth/permissions")).Select(p => p!.GetValue<string>()));
            await ReadAsync(await ownerA.PutAsJsonAsync($"/api/v1/staff/{b.UserId}/role", new { roleId = Role(roles, "cashier") }), HttpStatusCode.OK);
            Assert.Contains("payments.record", (await GetArrayAsync(staff, "/api/v1/auth/permissions")).Select(p => p!.GetValue<string>()));
            Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync($"/api/v1/invoices/{invoiceId}")).StatusCode);
        }

        // In their own business, B sees none of A's records, by id or in lists.
        using var ownerB = fixture.Client(b.Token);
        foreach (var url in new[]
        {
            $"/api/v1/customers/{sa.CustomerId}", $"/api/v1/orders/{orderId}", $"/api/v1/invoices/{invoiceId}",
            $"/api/v1/payments/{paymentId}", $"/api/v1/products/{sa.ProductId}", $"/api/v1/inventory/stock/skus/{sa.SkuId}",
        })
        {
            var status = (await ownerB.GetAsync(url)).StatusCode;
            Assert.True(status == HttpStatusCode.NotFound, $"{url} answered {status} to another business.");
        }

        foreach (var (url, id) in new[]
        {
            ("/api/v1/customers?pageSize=100", sa.CustomerId), ("/api/v1/orders?pageSize=100", orderId),
            ("/api/v1/invoices?pageSize=100", invoiceId), ("/api/v1/payments?pageSize=100", paymentId),
        })
        {
            var body = await (await ownerB.GetAsync(url)).Content.ReadAsStringAsync();
            Assert.DoesNotContain(id.ToString(), body, StringComparison.OrdinalIgnoreCase);
        }

        // Writes that point at A's records are refused.
        Assert.NotEqual(HttpStatusCode.Created, (await ownerB.PostAsJsonAsync("/api/v1/orders", new
        {
            customerId = sa.CustomerId, fulfillmentType = "collection", placeOfSupplyState = "Maharashtra",
            items = new[] { new { productSkuId = sa.SkuId, quantity = 1m } },
        })).StatusCode);
        Assert.NotEqual(HttpStatusCode.Created, (await ownerB.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/payments",
            new { paymentMethodId = await MethodAsync(ownerB, "cash"), amount = 1m })).StatusCode);

        // A token for A's business is useless once B's membership there ends.
        await ReadAsync(await ownerA.PutAsJsonAsync($"/api/v1/staff/{b.UserId}/status", new { isActive = false }), HttpStatusCode.OK);
        using (var former = fixture.Client(bInA))
            Assert.Equal(HttpStatusCode.Unauthorized, (await former.GetAsync($"/api/v1/invoices/{invoiceId}")).StatusCode);

        // Below the API, PostgreSQL itself hides A's rows from a connection working for B.
        foreach (var table in new[] { "customers", "orders", "invoices", "payments", "inventory_stock", "inventory_transactions", "products" })
            Assert.Equal(0L, await CountAsTenantAsync(b.TenantId, $"SELECT count(*) FROM {table} WHERE tenant_id = '{a.TenantId}'"));
        Assert.True(await CountAsTenantAsync(a.TenantId, $"SELECT count(*) FROM orders WHERE tenant_id = '{a.TenantId}'") > 0);
    }

    // ---------------------------------------------------------------- helpers

    private sealed record Setup(OnboardedOwner Owner, Guid CustomerId, Guid ProductId, Guid SkuId, Guid PriceListId, Guid WarehouseId);

    private sealed record Business(string Email, Guid UserId, string Token, Guid TenantId, Guid ShopId);

    /// <summary>GST on (exclusive 5%), one SKU at 100.00, a Maharashtra customer; inventory optional.</summary>
    private async Task<Setup> SetupAsync(OnboardedOwner owner, bool inventory, bool partialFulfillment = false)
    {
        using var client = fixture.Client(owner.Token);
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/shops/{owner.ShopId}/settings", new
        {
            general = new { displayName = "E2E Kirana", defaultLanguage = "en", timeZone = "Asia/Kolkata", dateFormat = "dd-MM-yyyy", currencyCode = "INR" },
            billing = new { invoiceFooterText = "Thank you", showLogoOnInvoice = false, defaultPaymentTermsDays = 7 },
            tax = new { gstEnabled = true, gstCalculationMode = "exclusive", businessGstin = "27AAPFU0939F1ZV" },
            orders = new { orderNumberPrefix = "ORD-", priceLockMode = "at_confirmation", requireOwnerConfirmation = true, allowPartialFulfillment = partialFulfillment },
            inventory = new { inventoryEnabled = false, allowNegativeStock = false },
        }), HttpStatusCode.OK);
        var warehouseId = Guid.Empty;
        if (inventory)
        {
            var settings = await ReadAsync(await client.PutAsJsonAsync("/api/v1/inventory/settings", new
            {
                inventoryEnabled = true, allowNegativeStock = false, lowStockAlertsEnabled = true, reserveStockOnConfirmation = true,
                requireAdjustmentApproval = true, stockValuationMethod = "weighted_average", defaultWarehouseId = (Guid?)null,
            }), HttpStatusCode.OK);
            warehouseId = Id(settings, "defaultWarehouseId");
        }

        var customerId = Id(await ReadAsync(await client.PostAsJsonAsync("/api/v1/customers", new
        {
            customerName = "Asha Traders", mobileNumber = "+919811100001", customerTypeId = RetailType, billingAddressLine1 = "5 Station Road",
            city = "Pune", state = "Maharashtra", country = "India", pinCode = "411002",
        }), HttpStatusCode.Created), "customerId");
        var category = await ReadAsync(await client.PostAsJsonAsync("/api/v1/product-categories", new { categoryName = "E2E Grains" }), HttpStatusCode.Created);
        var productId = Id(await ReadAsync(await client.PostAsJsonAsync("/api/v1/products", new
        {
            productName = "E2E Rice", productCategoryId = Id(category, "productCategoryId"), baseUnitId = Kg,
        }), HttpStatusCode.Created), "productId");
        var packaging = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/products/{productId}/packaging", new
        {
            packagingType = "fixed", sellingUnitId = Packet, packQuantity = 1m, packUnitId = Kg,
        }), HttpStatusCode.Created);
        var skuId = Id(await ReadAsync(await client.PostAsJsonAsync($"/api/v1/products/{productId}/skus", new
        {
            productPackagingOptionId = Id(packaging, "productPackagingOptionId"), skuCode = "E2E-RICE-1KG",
        }), HttpStatusCode.Created), "productSkuId");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata")).DateTime);
        var rate = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/shops/{owner.ShopId}/gst/rates", new
        {
            rateCode = "E2E5", rateName = "Five", ratePercentage = 5m, effectiveFrom = today.AddDays(-30), effectiveTo = (DateOnly?)null,
        }), HttpStatusCode.Created);
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/shops/{owner.ShopId}/gst/products/{productId}/configurations", new
        {
            productSkuId = skuId, gstTaxRateId = Id(rate, "gstTaxRateId"), isTaxExempt = false, hsnSacCode = "100630",
        }), HttpStatusCode.OK);
        var priceListId = Id(await ReadAsync(await client.PostAsJsonAsync("/api/v1/price-lists", new
        {
            priceListName = "E2E retail", priceListType = "retail", isDefault = true,
        }), HttpStatusCode.Created), "priceListId");
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/price-lists/{priceListId}/items", new
        {
            productSkuId = skuId, sellingPrice = 100m, reason = "Launch price",
        }), HttpStatusCode.OK);
        return new Setup(owner, customerId, productId, skuId, priceListId, warehouseId);
    }

    /// <summary>Creates a staff member with a password through the API and signs them in to the owner's business.</summary>
    private async Task<(string Token, Guid UserId)> AddStaffAsync(HttpClient owner, OnboardedOwner business, string roleCode, string label)
    {
        var roles = await GetArrayAsync(owner, "/api/v1/staff/roles");
        var email = $"{label}-{Guid.NewGuid():N}@example.com";
        var added = await ReadAsync(await owner.PostAsJsonAsync("/api/v1/staff", new { email, fullName = label, roleId = Role(roles, roleCode), password = StaffPassword }), HttpStatusCode.Created);
        return (await SelectTenantAsync(email, business.TenantId, StaffPassword), Id(added, "userId"));
    }

    private async Task<string> SelectTenantAsync(string email, Guid tenantId, string password = "Owner-Password-42!")
    {
        using var anonymous = fixture.Client();
        var login = await ReadAsync(await anonymous.PostAsJsonAsync("/api/v1/auth/login", new { email, password }), HttpStatusCode.OK);
        using var signedIn = fixture.Client(login["accessToken"]!.GetValue<string>());
        return (await ReadAsync(await signedIn.PostAsJsonAsync("/api/v1/auth/select-tenant", new { tenantId }), HttpStatusCode.OK))["accessToken"]!.GetValue<string>();
    }

    /// <summary>Sign-up through the public API: register, sign in, create the business with its first shop.</summary>
    private async Task<OnboardedOwner> SignUpAsync(HttpClient anonymous, string label, string email)
    {
        await ReadAsync(await anonymous.PostAsJsonAsync("/api/v1/auth/register", new { email, password = "Owner-Password-42!", fullName = $"{label} owner" }), HttpStatusCode.Created);
        var login = await ReadAsync(await anonymous.PostAsJsonAsync("/api/v1/auth/login", new { email, password = "Owner-Password-42!" }), HttpStatusCode.OK);
        Assert.Empty(login["tenants"]!.AsArray());
        using var signedIn = fixture.Client(login["accessToken"]!.GetValue<string>());
        var registered = await ReadAsync(await signedIn.PostAsJsonAsync("/api/v1/shops/register", ShopTestData.Create(shopName: $"{label} Stores")), HttpStatusCode.Created);
        var session = registered["session"]!;
        var userId = await Scalar<Guid>($"SELECT user_id FROM users WHERE email = '{email}'");
        return new OnboardedOwner(new Vyapar.Domain.Entities.Users.User { UserId = userId, Email = email, FullName = label },
            session["accessToken"]!.GetValue<string>(), registered["shop"]!["shopId"]!.GetValue<Guid>(), session["activeTenantId"]!.GetValue<Guid>());
    }

    private async Task<OnboardedOwnerWithEmail> SignUpBusinessAsync(HttpClient anonymous, string label)
    {
        var email = $"{label}-{Guid.NewGuid():N}@example.com";
        var owner = await SignUpAsync(anonymous, label, email);
        // Registration sends a verification e-mail (through the e-mail provider) with a single-use token.
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM email_verification_tokens t JOIN users u ON u.user_id = t.user_id WHERE u.email = '{email}' AND t.used_at IS NULL"));
        return new OnboardedOwnerWithEmail(owner, email);
    }

    private sealed record OnboardedOwnerWithEmail(OnboardedOwner Owner, string Email)
    {
        public string Token => Owner.Token;
        public Guid TenantId => Owner.TenantId;
        public Guid ShopId => Owner.ShopId;
        public Guid UserId => Owner.Owner.UserId;

        public static implicit operator OnboardedOwner(OnboardedOwnerWithEmail value) => value.Owner;
    }

    private static async Task FulfillAsync(HttpClient client, Guid orderId, Guid itemId, decimal quantity)
    {
        var fulfillment = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/bulk-orders/{orderId}/fulfillments", new
        {
            fulfillmentType = "collection", items = new[] { new { orderItemId = itemId, plannedQuantity = quantity } },
        }), HttpStatusCode.OK);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/bulk-orders/{orderId}/fulfillments/{Id(fulfillment, "orderFulfillmentId")}/record", new
        {
            fulfilledDate = DateOnly.FromDateTime(DateTime.UtcNow), items = new[] { new { orderItemId = itemId, fulfilledQuantity = quantity } },
        }), HttpStatusCode.OK);
    }

    private static Task<JsonNode> Stock(HttpClient client, Guid skuId) => GetAsync(client, $"/api/v1/inventory/stock/skus/{skuId}");

    private static async Task<Guid> MethodAsync(HttpClient client, string code) =>
        Id((await GetArrayAsync(client, "/api/v1/payment-methods")).Single(x => x!["methodCode"]!.GetValue<string>() == code)!, "paymentMethodId");

    private static Guid Role(JsonArray roles, string code) =>
        roles.Single(r => r!["roleCode"]!.GetValue<string>() == code)!["roleId"]!.GetValue<Guid>();

    private async Task DispatchAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var handlers = scope.ServiceProvider.GetServices<IOutboxMessageHandler>().ToList();
        await using var db = new VyaparDbContext(new DbContextOptionsBuilder<VyaparDbContext>().UseNpgsql(ApiTestFixture.AppConnectionString).Options, new TenantContext());
        var dispatcher = new OutboxDispatcher(new OutboxStore(db), handlers, Options.Create(new OutboxOptions()), new WorkerIdentity(), NullLogger<OutboxDispatcher>.Instance);
        while (await dispatcher.DispatchAsync(100, CancellationToken.None) > 0) { }
    }

    /// <summary>Runs a count as the application role (RLS applies) inside the given tenant's context.</summary>
    private static async Task<long> CountAsTenantAsync(Guid tenantId, string sql)
    {
        await using var connection = new NpgsqlConnection(ApiTestFixture.AppConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var set = new NpgsqlCommand($"SELECT set_config('app.current_tenant_id', '{tenantId}', true)", connection, transaction))
            await set.ExecuteScalarAsync();
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private static async Task<T> Scalar<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(ApiTestFixture.Connection);
        await connection.OpenAsync();
        return (T)(await new NpgsqlCommand(sql, connection).ExecuteScalarAsync())!;
    }

    private static Guid Id(JsonNode node, string property) => node[property]!.GetValue<Guid>();
}
#pragma warning restore CA1861
