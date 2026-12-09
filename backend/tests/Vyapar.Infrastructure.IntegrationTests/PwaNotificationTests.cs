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
using Vyapar.Application.Notifications;
using Vyapar.Domain.Entities.Inventory;
using Vyapar.Infrastructure.Configuration;
using Vyapar.Infrastructure.Notifications;
using Vyapar.Infrastructure.Outbox;
using Vyapar.Infrastructure.Persistence;
using Vyapar.Infrastructure.Persistence.Repositories.Inventory;
using static Vyapar.Infrastructure.IntegrationTests.ApiJson;

namespace Vyapar.Infrastructure.IntegrationTests;

/// <summary>
/// Prompt 19: offline draft sync (idempotent create, no overwriting newer server data), language preference and
/// localized notifications, push registration and delivery, payment-received and announcement notifications.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class PwaNotificationTests(ApiTestFixture fixture)
{
    private static readonly Guid Kg = Guid.Parse("00000000-0000-0000-0000-000000003001");
    private static readonly Guid Packet = Guid.Parse("00000000-0000-0000-0000-000000003008");
    private static readonly Guid RetailType = Guid.Parse("00000000-0000-0000-0000-000000002001");

    // ---------------------------------------------------------------- offline drafts

    [Fact]
    public async Task OfflineDraftCreateIsIdempotentAndStaleUpdatesAreRefused()
    {
        var s = await SetupAsync("pwa-draft");
        using var owner = fixture.Client(s.Owner.Token);
        var clientDraftId = Guid.NewGuid();
        object Draft(decimal quantity) => new
        {
            customerId = s.CustomerId, fulfillmentType = "collection", placeOfSupplyState = "Maharashtra", clientDraftId,
            items = new[] { new { productSkuId = s.SkuId, quantity } },
        };

        // The same offline draft synced twice (a lost response, a second tab) creates one order.
        var first = await ReadAsync(await owner.PostAsJsonAsync("/api/v1/orders", Draft(2m)), HttpStatusCode.Created);
        var again = await ReadAsync(await owner.PostAsJsonAsync("/api/v1/orders", Draft(2m)), HttpStatusCode.Created);
        Assert.Equal(Id(first, "orderId"), Id(again, "orderId"));
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM orders WHERE client_draft_id = '{clientDraftId}'"));

        // Someone else cannot take over (or read) that order through its draft id.
        var staff = await fixture.CreateUserAsync("pwa-draft-staff");
        await fixture.AddMemberAsync(s.Owner.TenantId, staff.UserId, "sales_staff");
        using var staffClient = fixture.Client(fixture.Token(staff, s.Owner.TenantId, s.Owner.ShopId));
        await ExpectConflict(staffClient.PostAsJsonAsync("/api/v1/orders", Draft(1m)), "client_draft_conflict");

        // An update based on the version the client saw succeeds; a later update from an older copy is refused.
        var orderId = Id(first, "orderId");
        var seen = first["updatedAt"]!.GetValue<DateTimeOffset>();
        object Update(decimal quantity, DateTimeOffset expected) => new
        {
            customerId = s.CustomerId, fulfillmentType = "collection", placeOfSupplyState = "Maharashtra", expectedUpdatedAt = expected,
            items = new[] { new { productSkuId = s.SkuId, quantity } },
        };
        var updated = await ReadAsync(await owner.PutAsJsonAsync($"/api/v1/orders/{orderId}", Update(3m, seen)), HttpStatusCode.OK);
        await ExpectConflict(owner.PutAsJsonAsync($"/api/v1/orders/{orderId}", Update(5m, seen)), "order_changed");
        var detail = await GetAsync(owner, $"/api/v1/orders/{orderId}");
        Assert.Equal(3m, detail["items"]![0]!["quantity"]!.GetValue<decimal>());

        // Without the check (older clients) updates behave as before.
        await ReadAsync(await owner.PutAsJsonAsync($"/api/v1/orders/{orderId}", new
        {
            customerId = s.CustomerId, fulfillmentType = "collection", placeOfSupplyState = "Maharashtra",
            items = new[] { new { productSkuId = s.SkuId, quantity = 4m } },
        }), HttpStatusCode.OK);
        Assert.NotEqual(updated["updatedAt"]!.GetValue<DateTimeOffset>(), (await GetAsync(owner, $"/api/v1/orders/{orderId}"))["updatedAt"]!.GetValue<DateTimeOffset>());
    }

    // ---------------------------------------------------------------- language

    [Fact]
    public async Task LanguagePreferenceIsSavedAndNotificationsUseIt()
    {
        var s = await SetupAsync("pwa-lang");
        var manager = await fixture.CreateUserAsync("pwa-lang-manager");
        await fixture.AddMemberAsync(s.Owner.TenantId, manager.UserId, "shop_manager");
        using var owner = fixture.Client(s.Owner.Token);
        using var managerClient = fixture.Client(fixture.Token(manager, s.Owner.TenantId, s.Owner.ShopId));

        var defaults = await GetAsync(managerClient, "/api/v1/auth/me/preferences");
        Assert.Equal("en", defaults["language"]!.GetValue<string>());
        Assert.Equal(["en", "hi", "mr"], defaults["supportedLanguages"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.Equal(HttpStatusCode.BadRequest, (await managerClient.PutAsJsonAsync("/api/v1/auth/me/preferences", new { language = "fr" })).StatusCode);
        Assert.Equal("hi", (await ReadAsync(await managerClient.PutAsJsonAsync("/api/v1/auth/me/preferences", new { language = "hi" }), HttpStatusCode.OK))["language"]!.GetValue<string>());
        Assert.Equal("hi", (await GetAsync(managerClient, "/api/v1/auth/me"))["preferredLanguage"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.Unauthorized, (await fixture.Client().GetAsync("/api/v1/auth/me/preferences")).StatusCode);

        var orderId = await DraftAsync(owner, s, 2m);
        await ReadAsync(await owner.PostAsJsonAsync($"/api/v1/orders/{orderId}/submit", new { }), HttpStatusCode.OK);
        await DispatchAsync();

        // The Hindi reader sees Hindi UI text; the customer's and order's names stay as entered.
        var item = Assert.Single((await GetAsync(managerClient, "/api/v1/notifications"))["items"]!.AsArray())!;
        Assert.Contains("पुष्टि की प्रतीक्षा में", item["title"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("Asha Traders", item["body"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("पुष्टि लंबित", item["body"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public void EveryNotificationTemplateIsTranslatedAndFallsBackToEnglish()
    {
        Assert.Empty(NotificationLocalizer.MissingTranslations());
        var request = new NotificationRequest(Guid.NewGuid(), "order_status", "ORD-1 is confirmed", "English body", null, "k", [],
            Template: new NotificationTemplate(NotificationTemplateKeys.OrderStatus,
                new Dictionary<string, string> { ["order"] = "ORD-1", ["customer"] = "Asha", ["from"] = "@pending_confirmation", ["to"] = "@confirmed", ["remark"] = "ok" }));
        Assert.Equal(("ORD-1 is confirmed", "English body"), NotificationLocalizer.Render(request, "en"));
        Assert.Equal(("ORD-1 is confirmed", "English body"), NotificationLocalizer.Render(request, "xx"));
        var marathi = NotificationLocalizer.Render(request, "mr");
        Assert.Equal("ORD-1: पुष्टी झाली", marathi.Title);
        Assert.Equal("Asha यांची ऑर्डर ORD-1 पुष्टी प्रलंबित वरून पुष्टी झाली मध्ये गेली. शेरा: ok", marathi.Body);
        Assert.Equal(("Untemplated", "Text"), NotificationLocalizer.Render(request with { Title = "Untemplated", Body = "Text", Template = null }, "hi"));
    }

    // ---------------------------------------------------------------- push

    [Fact]
    public async Task PushRegistrationIsValidatedAndNotificationsArePushedOnce()
    {
        var s = await SetupAsync("pwa-push");
        var manager = await fixture.CreateUserAsync("pwa-push-manager");
        await fixture.AddMemberAsync(s.Owner.TenantId, manager.UserId, "shop_manager");
        using var owner = fixture.Client(s.Owner.Token);
        using var managerClient = fixture.Client(fixture.Token(manager, s.Owner.TenantId, s.Owner.ShopId));
        var token = "tok-" + Guid.NewGuid().ToString("N");

        Assert.False((await GetAsync(managerClient, "/api/v1/notifications/push-config"))["enabled"]!.GetValue<bool>());
        Assert.Equal(HttpStatusCode.Unauthorized, (await fixture.Client().PostAsJsonAsync("/api/v1/notifications/push-subscriptions", new { token })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await managerClient.PostAsJsonAsync("/api/v1/notifications/push-subscriptions", new { token = "short" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await managerClient.PostAsJsonAsync("/api/v1/notifications/push-subscriptions", new { token = "has spaces and <tags> in it!!" })).StatusCode);
        var registered = await ReadAsync(await managerClient.PostAsJsonAsync("/api/v1/notifications/push-subscriptions", new { token }), HttpStatusCode.OK);
        Assert.Equal(1, registered["devices"]!.GetValue<int>());

        var orderId = await DraftAsync(owner, s, 2m);
        await ReadAsync(await owner.PostAsJsonAsync($"/api/v1/orders/{orderId}/submit", new { }), HttpStatusCode.OK);
        await DispatchAsync();
        var pushed = Assert.Single(fixture.Push.Sent, m => m.Token == token);
        Assert.Equal($"/orders/{orderId}", pushed.Link);
        Assert.Contains("needs confirmation", pushed.Title, StringComparison.Ordinal);
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM notifications WHERE recipient_user_id = '{manager.UserId}' AND pushed_at IS NULL"));

        // Handling the event again never pushes it twice.
        var message = await LoadMessageAsync($"tenant_id = '{s.Owner.TenantId}' AND event_type = 'orders.status_changed' AND payload->>'newStatus' = 'pending_confirmation'");
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetServices<IOutboxMessageHandler>().Single(h => h.EventType == OutboxEventTypes.OrderStatusChanged).HandleAsync(message, CancellationToken.None);
        Assert.Single(fixture.Push.Sent, m => m.Token == token);

        // A device used by someone else next belongs to them; the previous user cannot remove it.
        await ReadAsync(await owner.PostAsJsonAsync("/api/v1/notifications/push-subscriptions", new { token }), HttpStatusCode.OK);
        Assert.Equal(s.Owner.Owner.UserId, await Scalar<Guid>($"SELECT user_id FROM push_subscriptions WHERE token = '{token}'"));
        await ReadAsync(await managerClient.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/v1/notifications/push-subscriptions") { Content = JsonContent.Create(new { token }) }), HttpStatusCode.OK);
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM push_subscriptions WHERE token = '{token}'"));
        await ReadAsync(await owner.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/v1/notifications/push-subscriptions") { Content = JsonContent.Create(new { token }) }), HttpStatusCode.OK);
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM push_subscriptions WHERE token = '{token}'"));
    }

    [Fact]
    public async Task InvalidTokensAreRemovedAndShopsCanTurnPushOff()
    {
        var s = await SetupAsync("pwa-push-off");
        var staff = await fixture.CreateUserAsync("pwa-push-staff");
        await fixture.AddMemberAsync(s.Owner.TenantId, staff.UserId, "sales_staff");
        using var owner = fixture.Client(s.Owner.Token);
        using var staffClient = fixture.Client(fixture.Token(staff, s.Owner.TenantId, s.Owner.ShopId));
        var gone = "gone-" + Guid.NewGuid().ToString("N");
        var good = "tok-" + Guid.NewGuid().ToString("N");
        await ReadAsync(await staffClient.PostAsJsonAsync("/api/v1/notifications/push-subscriptions", new { token = gone }), HttpStatusCode.OK);

        await ReadAsync(await owner.PostAsJsonAsync("/api/v1/notifications/announcements", new { title = "Stock count", message = "Shop closes early on Friday." }), HttpStatusCode.Accepted);
        await DispatchAsync();
        // The browser had unsubscribed: its registration is deleted, the notification stays in the list.
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM push_subscriptions WHERE token = '{gone}'"));
        Assert.Equal(1, (await GetAsync(staffClient, "/api/v1/notifications/unread-count"))["unreadCount"]!.GetValue<int>());

        // Push off for announcements: still in-app, not pushed.
        await ReadAsync(await staffClient.PostAsJsonAsync("/api/v1/notifications/push-subscriptions", new { token = good }), HttpStatusCode.OK);
        var prefs = await ReadAsync(await owner.PutAsJsonAsync("/api/v1/notifications/preferences", new
        {
            items = new[] { new { category = "announcement", inAppEnabled = true, emailEnabled = false, pushEnabled = false } },
        }), HttpStatusCode.OK);
        Assert.False(prefs.AsArray().Single(p => p!["category"]!.GetValue<string>() == "announcement")!["pushEnabled"]!.GetValue<bool>());
        await ReadAsync(await owner.PostAsJsonAsync("/api/v1/notifications/announcements", new { title = "Holiday", message = "Closed on Monday." }), HttpStatusCode.Accepted);
        await DispatchAsync();
        Assert.Equal(2, (await GetAsync(staffClient, "/api/v1/notifications/unread-count"))["unreadCount"]!.GetValue<int>());
        Assert.DoesNotContain(fixture.Push.Sent, m => m.Token == good);
    }

    // ---------------------------------------------------------------- payments and announcements

    [Fact]
    public async Task PaymentsNotifyPaymentViewersExceptTheRecorder()
    {
        var s = await SetupAsync("pwa-pay");
        var manager = await fixture.CreateUserAsync("pwa-pay-manager");
        await fixture.AddMemberAsync(s.Owner.TenantId, manager.UserId, "shop_manager");
        var staff = await fixture.CreateUserAsync("pwa-pay-staff");
        await fixture.AddMemberAsync(s.Owner.TenantId, staff.UserId, "sales_staff");
        using var owner = fixture.Client(s.Owner.Token);
        using var managerClient = fixture.Client(fixture.Token(manager, s.Owner.TenantId, s.Owner.ShopId));
        using var staffClient = fixture.Client(fixture.Token(staff, s.Owner.TenantId, s.Owner.ShopId));
        var cash = Id((await GetArrayAsync(owner, "/api/v1/payment-methods")).Single(x => x!["methodCode"]!.GetValue<string>() == "cash")!, "paymentMethodId");

        var payment = await ReadAsync(await owner.PostAsJsonAsync("/api/v1/payments", new { customerId = s.CustomerId, paymentMethodId = cash, amount = 250m, allowAdvance = true }), HttpStatusCode.Created);
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM outbox_messages WHERE event_type = 'payments.recorded' AND idempotency_key = 'payment:{Id(payment, "paymentId"):N}'"));
        await DispatchAsync();

        var item = Assert.Single((await GetAsync(managerClient, "/api/v1/notifications"))["items"]!.AsArray())!;
        Assert.Equal("payment_received", item["category"]!.GetValue<string>());
        Assert.Equal($"/payments/{Id(payment, "paymentId")}", item["link"]!.GetValue<string>());
        Assert.Contains("₹250.00", item["body"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(0, (await GetAsync(owner, "/api/v1/notifications/unread-count"))["unreadCount"]!.GetValue<int>());
        Assert.Equal(0, (await GetAsync(staffClient, "/api/v1/notifications/unread-count"))["unreadCount"]!.GetValue<int>());
    }

    [Fact]
    public async Task AnnouncementsNeedSettingsPermissionAndReachTheWholeShop()
    {
        var s = await SetupAsync("pwa-announce");
        var staff = await fixture.CreateUserAsync("pwa-announce-staff");
        await fixture.AddMemberAsync(s.Owner.TenantId, staff.UserId, "sales_staff");
        var other = await fixture.OnboardAsync("pwa-announce-other");
        using var owner = fixture.Client(s.Owner.Token);
        using var staffClient = fixture.Client(fixture.Token(staff, s.Owner.TenantId, s.Owner.ShopId));
        using var otherClient = fixture.Client(other.Token);

        Assert.Equal(HttpStatusCode.Forbidden, (await staffClient.PostAsJsonAsync("/api/v1/notifications/announcements", new { title = "Hello", message = "From staff" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync("/api/v1/notifications/announcements", new { title = "Hi", message = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync("/api/v1/notifications/announcements", new { title = "Offer", message = "See this", link = "https://evil.example" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync("/api/v1/notifications/announcements", new { title = "Offer", message = "See this", link = "//evil.example" })).StatusCode);

        await ReadAsync(await owner.PostAsJsonAsync("/api/v1/notifications/announcements", new { title = "New price list", message = "Prices change on Monday.", link = "/price-lists" }), HttpStatusCode.Accepted);
        await DispatchAsync();
        var item = Assert.Single((await GetAsync(staffClient, "/api/v1/notifications"))["items"]!.AsArray())!;
        Assert.Equal("announcement", item["category"]!.GetValue<string>());
        Assert.Equal("/price-lists", item["link"]!.GetValue<string>());
        Assert.Equal(1, (await GetAsync(owner, "/api/v1/notifications/unread-count"))["unreadCount"]!.GetValue<int>());
        Assert.Equal(0, (await GetAsync(otherClient, "/api/v1/notifications/unread-count"))["unreadCount"]!.GetValue<int>());

        // Details are visible to the recipient only.
        var id = Id(item, "notificationId");
        Assert.Equal("New price list", (await GetAsync(staffClient, $"/api/v1/notifications/{id}"))["title"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/api/v1/notifications/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync($"/api/v1/notifications/{id}")).StatusCode);
    }

    // ---------------------------------------------------------------- helpers

    private static VyaparDbContext AppDb() =>
        new(new DbContextOptionsBuilder<VyaparDbContext>().UseNpgsql(ApiTestFixture.AppConnectionString).Options, new TenantContext());

    private async Task DispatchAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var handlers = scope.ServiceProvider.GetServices<IOutboxMessageHandler>().ToList();
        await using var db = AppDb();
        var dispatcher = new OutboxDispatcher(new OutboxStore(db), handlers, Options.Create(new OutboxOptions()), new WorkerIdentity(), NullLogger<OutboxDispatcher>.Instance);
        while (await dispatcher.DispatchAsync(100, CancellationToken.None) > 0) { }
    }

    private static async Task<OutboxMessage> LoadMessageAsync(string where)
    {
        await using var connection = new NpgsqlConnection(ApiTestFixture.Connection);
        await connection.OpenAsync();
        await using var reader = await new NpgsqlCommand($"SELECT outbox_message_id, tenant_id, shop_id, event_type, payload::text FROM outbox_messages WHERE {where} LIMIT 1", connection).ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return new OutboxMessage
        {
            OutboxMessageId = reader.GetGuid(0), TenantId = reader.GetGuid(1), ShopId = reader.GetGuid(2), EventType = reader.GetString(3), Payload = reader.GetString(4),
        };
    }

    private static async Task<T> Scalar<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(ApiTestFixture.Connection);
        await connection.OpenAsync();
        return (T)(await new NpgsqlCommand(sql, connection).ExecuteScalarAsync())!;
    }

    private static async Task ExpectConflict(Task<HttpResponseMessage> request, string code)
    {
        using var response = await request;
        var body = await ReadAsync(response, HttpStatusCode.Conflict);
        Assert.Equal(code, body["code"]!.GetValue<string>());
    }

    private static Guid Id(JsonNode node, string property) => node[property]!.GetValue<Guid>();

    private static async Task<Guid> DraftAsync(HttpClient client, Setup s, decimal quantity) =>
        Id(await ReadAsync(await client.PostAsJsonAsync("/api/v1/orders", new
        {
            customerId = s.CustomerId, fulfillmentType = "collection", placeOfSupplyState = "Maharashtra",
            items = new[] { new { productSkuId = s.SkuId, quantity } },
        }), HttpStatusCode.Created), "orderId");

    private async Task<Setup> SetupAsync(string label)
    {
        var owner = await fixture.OnboardAsync(label);
        using var client = fixture.Client(owner.Token);
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/shops/{owner.ShopId}/settings", new
        {
            general = new { displayName = "Sharma Kirana", defaultLanguage = "en", timeZone = "Asia/Kolkata", dateFormat = "dd-MM-yyyy", currencyCode = "INR" },
            billing = new { invoiceFooterText = "Thank you", showLogoOnInvoice = false, defaultPaymentTermsDays = 7 },
            tax = new { gstEnabled = false, gstCalculationMode = "exclusive", businessGstin = (string?)null },
            orders = new { orderNumberPrefix = "ORD-", priceLockMode = "at_confirmation", requireOwnerConfirmation = true, allowPartialFulfillment = false },
            inventory = new { inventoryEnabled = false, allowNegativeStock = false },
        }), HttpStatusCode.OK);
        var customerId = Id(await ReadAsync(await client.PostAsJsonAsync("/api/v1/customers", new
        {
            customerName = "Asha Traders", mobileNumber = "+919811100001", customerTypeId = RetailType, billingAddressLine1 = "5 Station Road",
            city = "Pune", state = "Maharashtra", country = "India", pinCode = "411002",
        }), HttpStatusCode.Created), "customerId");
        var category = await ReadAsync(await client.PostAsJsonAsync("/api/v1/product-categories", new { categoryName = "PWA Grains" }), HttpStatusCode.Created);
        var productId = Id(await ReadAsync(await client.PostAsJsonAsync("/api/v1/products", new
        {
            productName = "PWA Rice", productCategoryId = Id(category, "productCategoryId"), baseUnitId = Kg,
        }), HttpStatusCode.Created), "productId");
        var packaging = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/products/{productId}/packaging", new
        {
            packagingType = "fixed", sellingUnitId = Packet, packQuantity = 1m, packUnitId = Kg,
        }), HttpStatusCode.Created);
        var skuId = Id(await ReadAsync(await client.PostAsJsonAsync($"/api/v1/products/{productId}/skus", new
        {
            productPackagingOptionId = Id(packaging, "productPackagingOptionId"), skuCode = "PWA-RICE-1KG",
        }), HttpStatusCode.Created), "productSkuId");
        var priceListId = Id(await ReadAsync(await client.PostAsJsonAsync("/api/v1/price-lists", new
        {
            priceListName = "PWA retail", priceListType = "retail", isDefault = true,
        }), HttpStatusCode.Created), "priceListId");
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/price-lists/{priceListId}/items", new
        {
            productSkuId = skuId, sellingPrice = 100m, reason = "Launch price",
        }), HttpStatusCode.OK);
        return new Setup(owner, customerId, skuId);
    }

    private sealed record Setup(OnboardedOwner Owner, Guid CustomerId, Guid SkuId);
}
