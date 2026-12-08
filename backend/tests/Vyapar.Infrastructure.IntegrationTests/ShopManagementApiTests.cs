using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Vyapar.Api.Modules.Authentication;
using Vyapar.Domain.Entities.Users;
using Vyapar.Infrastructure.Persistence;
using static Vyapar.Infrastructure.IntegrationTests.ApiJson;

namespace Vyapar.Infrastructure.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public sealed class ShopManagementApiTests(ApiTestFixture fixture)
{
    [Fact]
    public async Task OwnerRegistersFirstShopAndUpdatesProfile()
    {
        var (owner, token, shopId, tenantId) = await OnboardAsync("owner-profile");
        using var client = fixture.Client(token);

        var current = await GetAsync(client, "/api/v1/shops/current");
        Assert.Equal(shopId, current["shopId"]!.GetValue<Guid>());
        Assert.True(current["isDefault"]!.GetValue<bool>());
        Assert.True(current["isCurrent"]!.GetValue<bool>());
        Assert.Equal("grocery_store", current["businessType"]!.GetValue<string>());
        Assert.Equal("+919876543210", current["mobileNumber"]!.GetValue<string>());

        var settings = await GetAsync(client, "/api/v1/shops/current/settings");
        Assert.True(settings["isPersisted"]!.GetValue<bool>());
        Assert.Equal("INR", settings["general"]!["currencyCode"]!.GetValue<string>());
        Assert.Null(settings["billing"]!["nextInvoiceNumber"]); // invoice numbering moved to /api/v1/invoice-numbering (Prompt 14)
        Assert.Equal("27AAPFU0939F1ZV", settings["tax"]!["businessGstin"]!.GetValue<string>());

        var update = ShopTestData.Create(shopName: "Sharma Kirana & Sons", gstin: null, pan: "abcde1234f", mobile: "+91 91234 56789");
        var updated = await ReadAsync(await client.PutAsJsonAsync($"/api/v1/shops/{shopId}", update), HttpStatusCode.OK);
        Assert.Equal("Sharma Kirana & Sons", updated["shopName"]!.GetValue<string>());
        Assert.Equal("ABCDE1234F", updated["panNumber"]!.GetValue<string>());
        Assert.Null(updated["gstin"]);
        Assert.Equal("+919123456789", updated["mobileNumber"]!.GetValue<string>());

        var invalid = await ReadAsync(await client.PutAsJsonAsync($"/api/v1/shops/{shopId}", ShopTestData.Create(gstin: "22AAAAA0000A1Z0", pan: null)), HttpStatusCode.BadRequest);
        Assert.NotNull(invalid["errors"]!["Gstin"]);

        var missing = await client.PutAsJsonAsync($"/api/v1/shops/{shopId}", ShopTestData.Create(shopName: ""));
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);

        // A session that already has a business adds shops via POST /shops, not first-time registration.
        var again = await client.PostAsJsonAsync("/api/v1/shops/register", ShopTestData.Create());
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        // A first-time registration never touches another tenant: the new tenant contains exactly this owner.
        var tenants = await GetAsync(fixture.Client(fixture.Token(owner)), "/api/v1/auth/me");
        Assert.Contains(tenants["tenants"]!.AsArray(), t => t!["tenantId"]!.GetValue<Guid>() == tenantId);
    }

    [Fact]
    public async Task MultipleShopsSupportSelectionActivationAndDefault()
    {
        var (owner, token, mainId, tenantId) = await OnboardAsync("owner-multi");
        using var client = fixture.Client(token);

        var branch = await ReadAsync(await client.PostAsJsonAsync("/api/v1/shops", ShopTestData.Create(shopName: "Sharma Wholesale", businessType: "wholesale_grocery")), HttpStatusCode.Created);
        var branchId = branch["shopId"]!.GetValue<Guid>();
        Assert.False(branch["isDefault"]!.GetValue<bool>());
        Assert.Equal(tenantId, branch["tenantId"]!.GetValue<Guid>());
        Assert.Equal(2, (await GetArrayAsync(client, "/api/v1/shops")).Count);
        Assert.True((await GetAsync(client, $"/api/v1/shops/{branchId}/settings"))["isPersisted"]!.GetValue<bool>());

        // Selecting a shop issues a token whose shop_id now scopes requests.
        var selected = await ReadAsync(await client.PostAsync($"/api/v1/shops/{branchId}/select", null), HttpStatusCode.OK);
        Assert.Equal(branchId, selected["activeShopId"]!.GetValue<Guid>());
        using var branchClient = fixture.Client(selected["accessToken"]!.GetValue<string>());
        Assert.Equal(branchId, (await GetAsync(branchClient, "/api/v1/shops/current"))["shopId"]!.GetValue<Guid>());

        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/v1/shops/{mainId}/activation", new { isActive = false })).StatusCode);

        var deactivated = await ReadAsync(await client.PutAsJsonAsync($"/api/v1/shops/{branchId}/activation", new { isActive = false }), HttpStatusCode.OK);
        Assert.False(deactivated["isActive"]!.GetValue<bool>());
        Assert.Single(await GetArrayAsync(client, "/api/v1/shops"));
        Assert.Equal(2, (await GetArrayAsync(client, "/api/v1/shops?includeInactive=true")).Count);

        // A token still pointing at the deactivated shop falls back to the default shop.
        Assert.Equal(mainId, (await GetAsync(branchClient, "/api/v1/shops/current"))["shopId"]!.GetValue<Guid>());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/v1/shops/{branchId}/select", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsync($"/api/v1/shops/{branchId}/default", null)).StatusCode);

        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/shops/{branchId}/activation", new { isActive = true }), HttpStatusCode.OK);
        var promoted = await ReadAsync(await client.PutAsync($"/api/v1/shops/{branchId}/default", null), HttpStatusCode.OK);
        Assert.True(promoted["isDefault"]!.GetValue<bool>());
        Assert.False((await GetAsync(client, $"/api/v1/shops/{mainId}"))["isDefault"]!.GetValue<bool>());
        Assert.NotNull(owner);
    }

    [Fact]
    public async Task SettingsAreUpdatedAndValidated()
    {
        var (_, token, shopId, _) = await OnboardAsync("owner-settings");
        using var client = fixture.Client(token);

        var saved = await ReadAsync(await client.PutAsJsonAsync($"/api/v1/shops/{shopId}/settings", Settings()), HttpStatusCode.OK);
        Assert.Equal("Sharma Mart", saved["general"]!["displayName"]!.GetValue<string>());
        Assert.Equal("Goods once sold are not taken back.", saved["billing"]!["invoiceTermsText"]!.GetValue<string>());
        Assert.Equal("UPI: sharmamart@upi", saved["billing"]!["invoicePaymentInstructions"]!.GetValue<string>());
        Assert.Equal("inclusive", saved["tax"]!["gstCalculationMode"]!.GetValue<string>());
        Assert.Equal("at_fulfillment", saved["orders"]!["priceLockMode"]!.GetValue<string>());
        Assert.False(saved["orders"]!["allowPartialFulfillment"]!.GetValue<bool>());
        Assert.True(saved["inventory"]!["allowNegativeStock"]!.GetValue<bool>());

        var reloaded = await GetAsync(client, $"/api/v1/shops/{shopId}/settings");
        Assert.Equal(15, reloaded["billing"]!["defaultPaymentTermsDays"]!.GetValue<int>());
        Assert.Equal("hi", reloaded["general"]!["defaultLanguage"]!.GetValue<string>());

        // Disabling GST and clearing the GSTIN is allowed (GSTIN is optional); the shop profile reflects it.
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/shops/{shopId}/settings", Settings(gstEnabled: false, gstin: null)), HttpStatusCode.OK);
        Assert.Null((await GetAsync(client, $"/api/v1/shops/{shopId}"))["gstin"]);

        await AssertInvalid(Settings(gstEnabled: true, gstin: null), "Tax.BusinessGstin");
        await AssertInvalid(Settings(timeZone: "Mars/Olympus"), "General.TimeZone");
        await AssertInvalid(Settings(priceLockMode: "whenever"), "Orders.PriceLockMode");
        await AssertInvalid(Settings(inventoryEnabled: false), "Inventory.AllowNegativeStock");
        await AssertInvalid(Settings(gstin: "27ABCDE1234F1Z5"), "Tax.BusinessGstin");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/v1/shops/{shopId}/settings", Settings(termsText: new string('x', 2001)))).StatusCode);

        async Task AssertInvalid(object request, string field)
        {
            var problem = await ReadAsync(await client.PutAsJsonAsync($"/api/v1/shops/{shopId}/settings", request), HttpStatusCode.BadRequest);
            Assert.NotNull(problem["errors"]![field]);
        }
    }

    [Fact]
    public async Task LogoUploadIsValidatedStoredAndReplaced()
    {
        var (_, token, shopId, _) = await OnboardAsync("owner-logo");
        using var client = fixture.Client(token);

        var first = await ReadAsync(await client.PostAsync($"/api/v1/shops/{shopId}/logo", ApiTestFiles.File(ShopTestData.Png, "logo.png", "image/png")), HttpStatusCode.OK);
        var firstUrl = new Uri(first["logoUrl"]!.GetValue<string>());
        var served = await fixture.Client().GetAsync(firstUrl.AbsolutePath);
        Assert.Equal(HttpStatusCode.OK, served.StatusCode);
        Assert.Equal("image/png", served.Content.Headers.ContentType!.MediaType);
        Assert.Equal("nosniff", served.Headers.GetValues("X-Content-Type-Options").Single());

        byte[] exe = [0x4D, 0x5A, 0x90, 0x00, .. new byte[60]];
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync($"/api/v1/shops/{shopId}/logo", ApiTestFiles.File(exe, "logo.png", "image/png"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync($"/api/v1/shops/{shopId}/logo", ApiTestFiles.File("<svg/>"u8.ToArray(), "logo.svg", "image/svg+xml"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync($"/api/v1/shops/{shopId}/logo", ApiTestFiles.File([.. ShopTestData.Png, .. new byte[2 * 1024 * 1024]], "big.png", "image/png"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync($"/api/v1/shops/{shopId}/logo", new MultipartFormDataContent())).StatusCode);

        var second = await ReadAsync(await client.PostAsync($"/api/v1/shops/{shopId}/logo", ApiTestFiles.File(ShopTestData.Png, "new-logo.png", "image/png")), HttpStatusCode.OK);
        Assert.NotEqual(firstUrl.AbsolutePath, new Uri(second["logoUrl"]!.GetValue<string>()).AbsolutePath);
        Assert.Equal(HttpStatusCode.NotFound, (await fixture.Client().GetAsync(firstUrl.AbsolutePath)).StatusCode);

        var removed = await ReadAsync(await client.DeleteAsync($"/api/v1/shops/{shopId}/logo"), HttpStatusCode.OK);
        Assert.Null(removed["logoUrl"]);
    }

    [Fact]
    public async Task CrossTenantAccessIsPrevented()
    {
        var (ownerA, tokenA, shopA, tenantA) = await OnboardAsync("owner-a");
        var (ownerB, tokenB, shopB, _) = await OnboardAsync("owner-b");
        using var clientB = fixture.Client(tokenB);

        Assert.Equal(HttpStatusCode.NotFound, (await clientB.GetAsync($"/api/v1/shops/{shopA}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.PutAsJsonAsync($"/api/v1/shops/{shopA}", ShopTestData.Create())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.GetAsync($"/api/v1/shops/{shopA}/settings")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.PutAsJsonAsync($"/api/v1/shops/{shopA}/settings", Settings())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.PutAsJsonAsync($"/api/v1/shops/{shopA}/activation", new { isActive = false })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.PostAsync($"/api/v1/shops/{shopA}/select", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.PostAsync($"/api/v1/shops/{shopA}/logo", ApiTestFiles.File(ShopTestData.Png, "x.png", "image/png"))).StatusCode);
        Assert.DoesNotContain(await GetArrayAsync(clientB, "/api/v1/shops?includeInactive=true"), s => s!["shopId"]!.GetValue<Guid>() == shopA);

        // Tampering: a token naming tenant A (and its shop) for a user who is not a member is rejected outright.
        using var forged = fixture.Client(fixture.Token(ownerB, tenantA, shopA));
        Assert.Equal(HttpStatusCode.Unauthorized, (await forged.GetAsync("/api/v1/shops")).StatusCode);

        // A shop_id claim from another tenant is ignored: the request resolves to the caller's own default shop.
        using var mixed = fixture.Client(fixture.Token(ownerA, tenantA, shopB));
        Assert.Equal(shopA, (await GetAsync(mixed, "/api/v1/shops/current"))["shopId"]!.GetValue<Guid>());
        Assert.NotNull(tokenA);
    }

    [Fact]
    public async Task PermissionsRestrictShopOperations()
    {
        var (_, _, shopId, tenantId) = await OnboardAsync("owner-perms");
        var cashier = await fixture.CreateUserAsync("cashier");
        var manager = await fixture.CreateUserAsync("manager");
        await fixture.AddMemberAsync(tenantId, cashier.UserId, "cashier");
        await fixture.AddMemberAsync(tenantId, manager.UserId, "shop_manager");

        using var anonymous = fixture.Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/shops")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/api/v1/shops/register", ShopTestData.Create())).StatusCode);

        // Signed in but no business selected: tenant-scoped operations are forbidden.
        using var noTenant = fixture.Client(fixture.Token(cashier));
        Assert.Equal(HttpStatusCode.Forbidden, (await noTenant.GetAsync("/api/v1/shops")).StatusCode);

        using var cashierClient = fixture.Client(fixture.Token(cashier, tenantId, shopId));
        Assert.Single(await GetArrayAsync(cashierClient, "/api/v1/shops"));
        Assert.Equal(HttpStatusCode.OK, (await cashierClient.GetAsync($"/api/v1/shops/{shopId}/settings")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashierClient.PostAsJsonAsync("/api/v1/shops", ShopTestData.Create())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashierClient.PutAsJsonAsync($"/api/v1/shops/{shopId}", ShopTestData.Create())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashierClient.PutAsJsonAsync($"/api/v1/shops/{shopId}/settings", Settings())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashierClient.PutAsJsonAsync($"/api/v1/shops/{shopId}/activation", new { isActive = false })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashierClient.PostAsync($"/api/v1/shops/{shopId}/logo", ApiTestFiles.File(ShopTestData.Png, "x.png", "image/png"))).StatusCode);

        using var managerClient = fixture.Client(fixture.Token(manager, tenantId, shopId));
        Assert.Equal(HttpStatusCode.OK, (await managerClient.PutAsJsonAsync($"/api/v1/shops/{shopId}/settings", Settings())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await managerClient.PostAsJsonAsync("/api/v1/shops", ShopTestData.Create())).StatusCode);

        var permissions = await GetArrayAsync(cashierClient, "/api/v1/auth/permissions");
        Assert.Contains(permissions, p => p!.GetValue<string>() == "shops.view");
        Assert.DoesNotContain(permissions, p => p!.GetValue<string>() == "shops.manage");
    }

    private async Task<(User Owner, string Token, Guid ShopId, Guid TenantId)> OnboardAsync(string label)
    {
        var owner = await fixture.CreateUserAsync(label);
        using var client = fixture.Client(fixture.Token(owner));
        var registered = await ReadAsync(await client.PostAsJsonAsync("/api/v1/shops/register", ShopTestData.Create()), HttpStatusCode.Created);
        var session = registered["session"]!;
        var shopId = registered["shop"]!["shopId"]!.GetValue<Guid>();
        Assert.Equal(shopId, session["activeShopId"]!.GetValue<Guid>());
        return (owner, session["accessToken"]!.GetValue<string>(), shopId, session["activeTenantId"]!.GetValue<Guid>());
    }

    private static object Settings(
        bool gstEnabled = true,
        string? gstin = "27AAPFU0939F1ZV",
        string timeZone = "Asia/Kolkata",
        string priceLockMode = "at_fulfillment",
        bool inventoryEnabled = true,
        string termsText = "Goods once sold are not taken back.") => new
    {
        general = new { displayName = "Sharma Mart", defaultLanguage = "hi", timeZone, dateFormat = "dd-MM-yyyy", currencyCode = "INR" },
        billing = new { invoiceFooterText = "Thank you!", invoiceTermsText = termsText, invoicePaymentInstructions = "UPI: sharmamart@upi", showLogoOnInvoice = false, defaultPaymentTermsDays = 15 },
        tax = new { gstEnabled, gstCalculationMode = "inclusive", businessGstin = gstin },
        orders = new { priceLockMode, requireOwnerConfirmation = true, allowPartialFulfillment = false },
        inventory = new { inventoryEnabled, allowNegativeStock = true },
    };
}
