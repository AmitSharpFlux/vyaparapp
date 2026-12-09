using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using static Vyapar.Infrastructure.IntegrationTests.ApiJson;

namespace Vyapar.Infrastructure.IntegrationTests;

/// <summary>Staff management: adding people with a role, changing roles, deactivation and the last-owner rule.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class StaffApiTests(ApiTestFixture fixture)
{
    private const string Password = "Staff@12345";

    [Fact]
    public async Task OwnerAddsStaffWhoSignInWithTheirRole()
    {
        var owner = await fixture.OnboardAsync("staff-owner");
        using var client = fixture.Client(owner.Token);

        var roles = await GetArrayAsync(client, "/api/v1/staff/roles");
        Assert.Equal(["shop_owner", "cashier", "inventory_manager", "sales_staff", "shop_manager"], roles.Select(r => r!["roleCode"]!.GetValue<string>()));
        var only = Assert.Single(await GetArrayAsync(client, "/api/v1/staff"));
        Assert.True(only!["isCurrentUser"]!.GetValue<bool>());
        Assert.Equal("Shop Owner", only["roleName"]!.GetValue<string>());

        // A new email needs a password; the person can then sign in to this business only with that role.
        var email = $"cashier-{Guid.NewGuid():N}@example.com";
        Assert.NotNull((await ReadAsync(await client.PostAsJsonAsync("/api/v1/staff", new { email, fullName = "New Cashier", roleId = Role(roles, "cashier") }), HttpStatusCode.BadRequest))["errors"]!["Password"]);
        var added = await ReadAsync(await client.PostAsJsonAsync("/api/v1/staff", new { email = email.ToUpperInvariant(), fullName = " New Cashier ", mobileNumber = "+919800000001", roleId = Role(roles, "cashier"), password = Password }), HttpStatusCode.Created);
        Assert.Equal(email, added["email"]!.GetValue<string>());
        Assert.Equal("New Cashier", added["fullName"]!.GetValue<string>());
        Assert.Equal("Cashier", added["roleName"]!.GetValue<string>());
        var cashierId = added["userId"]!.GetValue<Guid>();
        Assert.Equal("already_member", (await ReadAsync(await client.PostAsJsonAsync("/api/v1/staff", new { email, fullName = "Again", roleId = Role(roles, "cashier"), password = Password }), HttpStatusCode.Conflict))["code"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/staff", new { email = "x-" + email, fullName = "Admin", roleId = Guid.Parse("00000000-0000-0000-0000-000000000001"), password = Password })).StatusCode);

        var cashierToken = await SignInAsync(email, owner.TenantId);
        using var cashier = fixture.Client(cashierToken);
        var permissions = await GetArrayAsync(cashier, "/api/v1/auth/permissions");
        Assert.Contains("payments.record", permissions.Select(p => p!.GetValue<string>()));
        Assert.DoesNotContain("users.manage", permissions.Select(p => p!.GetValue<string>()));
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync("/api/v1/staff")).StatusCode);

        // A role change applies to the next request.
        var promoted = await ReadAsync(await client.PutAsJsonAsync($"/api/v1/staff/{cashierId}/role", new { roleId = Role(roles, "shop_manager") }), HttpStatusCode.OK);
        Assert.Equal("Shop Manager", promoted["roleName"]!.GetValue<string>());
        Assert.Contains("payments.reverse", (await GetArrayAsync(cashier, "/api/v1/auth/permissions")).Select(p => p!.GetValue<string>()));

        // Deactivation ends access to this business at once; reactivation restores it.
        Assert.Equal("inactive", (await ReadAsync(await client.PutAsJsonAsync($"/api/v1/staff/{cashierId}/status", new { isActive = false }), HttpStatusCode.OK))["membershipStatus"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.Unauthorized, (await cashier.GetAsync("/api/v1/orders")).StatusCode);
        Assert.Equal("member_inactive", (await ReadAsync(await client.PutAsJsonAsync($"/api/v1/staff/{cashierId}/role", new { roleId = Role(roles, "cashier") }), HttpStatusCode.Conflict))["code"]!.GetValue<string>());
        Assert.Equal("inactive", (await GetArrayAsync(client, "/api/v1/staff")).Single(x => x!["userId"]!.GetValue<Guid>() == cashierId)!["membershipStatus"]!.GetValue<string>());
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/staff/{cashierId}/status", new { isActive = true }), HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.OK, (await cashier.GetAsync("/api/v1/orders")).StatusCode);

        // Nobody changes or deactivates themselves.
        Assert.Equal("own_account", (await ReadAsync(await client.PutAsJsonAsync($"/api/v1/staff/{owner.Owner.UserId}/role", new { roleId = Role(roles, "cashier") }), HttpStatusCode.Conflict))["code"]!.GetValue<string>());
        Assert.Equal("own_account", (await ReadAsync(await client.PutAsJsonAsync($"/api/v1/staff/{owner.Owner.UserId}/status", new { isActive = false }), HttpStatusCode.Conflict))["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task ExistingSignInsAreLinkedAndTheLastOwnerStays()
    {
        var first = await fixture.OnboardAsync("staff-first");
        var second = await fixture.OnboardAsync("staff-second");
        using var client = fixture.Client(first.Token);
        var roles = await GetArrayAsync(client, "/api/v1/staff/roles");

        // The second business's owner joins the first as sales staff, keeping their own sign-in; nobody else sees them.
        var linked = await ReadAsync(await client.PostAsJsonAsync("/api/v1/staff", new { email = second.Owner.Email, fullName = "Ignored", roleId = Role(roles, "sales_staff") }), HttpStatusCode.Created);
        Assert.Equal(second.Owner.UserId, linked["userId"]!.GetValue<Guid>());
        Assert.Equal("Sales Staff", linked["roleName"]!.GetValue<string>());
        using var secondClient = fixture.Client(second.Token);
        Assert.Single(await GetArrayAsync(secondClient, "/api/v1/staff"));
        Assert.Equal(HttpStatusCode.NotFound, (await secondClient.PutAsJsonAsync($"/api/v1/staff/{first.Owner.UserId}/status", new { isActive = false })).StatusCode);

        // With a single owner, nobody can demote or deactivate them (here a platform admin who holds users.manage).
        var admin = await fixture.CreateUserAsync("staff-admin");
        await fixture.AddMemberAsync(first.TenantId, admin.UserId, "saas_admin");
        using var adminClient = fixture.Client(fixture.Token(admin, first.TenantId, first.ShopId));
        Assert.Equal("last_owner", (await ReadAsync(await adminClient.PutAsJsonAsync($"/api/v1/staff/{first.Owner.UserId}/role", new { roleId = Role(roles, "shop_manager") }), HttpStatusCode.Conflict))["code"]!.GetValue<string>());
        Assert.Equal("last_owner", (await ReadAsync(await adminClient.PutAsJsonAsync($"/api/v1/staff/{first.Owner.UserId}/status", new { isActive = false }), HttpStatusCode.Conflict))["code"]!.GetValue<string>());

        // Once someone else is an owner, the first owner can be moved to another role.
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/staff/{second.Owner.UserId}/role", new { roleId = Role(roles, "shop_owner") }), HttpStatusCode.OK);
        Assert.Equal("Shop Manager", (await ReadAsync(await adminClient.PutAsJsonAsync($"/api/v1/staff/{first.Owner.UserId}/role", new { roleId = Role(roles, "shop_manager") }), HttpStatusCode.OK))["roleName"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/staff")).StatusCode);
    }

    private static Guid Role(JsonArray roles, string code) =>
        roles.Single(r => r!["roleCode"]!.GetValue<string>() == code)!["roleId"]!.GetValue<Guid>();

    private async Task<string> SignInAsync(string email, Guid tenantId)
    {
        using var anonymous = fixture.Client();
        var login = await ReadAsync(await anonymous.PostAsJsonAsync("/api/v1/auth/login", new { email, password = Password }), HttpStatusCode.OK);
        using var signedIn = fixture.Client(login["accessToken"]!.GetValue<string>());
        var session = await ReadAsync(await signedIn.PostAsJsonAsync("/api/v1/auth/select-tenant", new { tenantId }), HttpStatusCode.OK);
        return session["accessToken"]!.GetValue<string>();
    }
}
