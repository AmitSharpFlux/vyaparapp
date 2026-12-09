#pragma warning disable CA1861 // inline request payloads in tests
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Vyapar.Api.Configuration;
using Vyapar.Api.Modules.Authentication;
using Vyapar.Domain.Entities.Users;
using Vyapar.Infrastructure.Persistence;
using static Vyapar.Infrastructure.IntegrationTests.ApiJson;

namespace Vyapar.Infrastructure.IntegrationTests;

/// <summary>Prompt 20 security hardening: sessions, rate limits, headers, configuration and database-role guards.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class SecurityHardeningTests(ApiTestFixture fixture)
{
    private const string Password = "Correct-Horse-42!";

    [Fact]
    public async Task ReusingARotatedRefreshTokenEndsEverySessionOfThatPerson()
    {
        var email = await UserWithPasswordAsync("reuse");
        using var client = fixture.Client();
        var first = await LoginAsync(client, email);
        var second = await RefreshAsync(client, first);
        Assert.NotNull(second);

        // Two tabs refreshing at the same moment: the late one is refused, the new session survives.
        Assert.Null(await RefreshAsync(client, first));
        var third = await RefreshAsync(client, second!);
        Assert.NotNull(third);

        // The same rotated token arriving minutes later was copied: every session of the person is revoked.
        await ApiTestFixture.ExecuteAsync($"UPDATE refresh_tokens SET revoked_at = now() - interval '5 minutes' WHERE token_hash = '{SecureTokenService.Hash(Uri.UnescapeDataString(first))}'");
        var other = await LoginAsync(client, email);
        Assert.Null(await RefreshAsync(client, first));
        Assert.Null(await RefreshAsync(client, third!));
        Assert.Null(await RefreshAsync(client, other));
    }

    [Fact]
    public async Task ChangingThePasswordSignsOutOtherSessionsAndDeactivationStopsRefresh()
    {
        var email = await UserWithPasswordAsync("change");
        using var client = fixture.Client();
        var phone = await LoginAsync(client, email);
        var laptopLogin = await ReadAsync(await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = Password }), HttpStatusCode.OK);

        // Changed from the laptop: the laptop stays signed in, the phone is signed out.
        using var laptop = fixture.Client(laptopLogin["accessToken"]!.GetValue<string>());
        var laptopRefresh = await LoginAsync(client, email);
        using var change = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/change-password")
        {
            Content = JsonContent.Create(new { currentPassword = Password, newPassword = "Another-Horse-43!" }),
        };
        change.Headers.Add("Cookie", $"{RefreshTokenCookie.Name}={laptopRefresh}");
        Assert.Equal(HttpStatusCode.NoContent, (await laptop.SendAsync(change)).StatusCode);
        Assert.Null(await RefreshAsync(client, phone));
        var kept = await RefreshAsync(client, laptopRefresh);
        Assert.NotNull(kept);

        // A deactivated person gets no new access token.
        await ApiTestFixture.ExecuteAsync($"UPDATE users SET is_active = false WHERE email = '{email}'");
        Assert.Null(await RefreshAsync(client, kept!));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = "Another-Horse-43!" })).StatusCode);
    }

    [Fact]
    public async Task UnknownAndWrongSignInsLookTheSame()
    {
        var email = await UserWithPasswordAsync("enum");
        using var client = fixture.Client();
        var unknown = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = "nobody-" + email, password = Password });
        var wrong = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = "wrong-password-1" });
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        var a = System.Text.Json.Nodes.JsonNode.Parse(await unknown.Content.ReadAsStringAsync())!.AsObject();
        var b = System.Text.Json.Nodes.JsonNode.Parse(await wrong.Content.ReadAsStringAsync())!.AsObject();
        a.Remove("traceId");
        b.Remove("traceId");
        Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(a, b), "Unknown e-mail and wrong password get the same answer.");
        // Password reset never reveals whether the address exists.
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email = "nobody-" + email })).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email })).StatusCode);
    }

    [Fact]
    public async Task SignInAndAccountEndpointsAreRateLimitedWithRetryAfter()
    {
        // A separate server so the shared test server's limits are not used up.
        await using var limited = fixture.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Configure<SecurityOptions>(o => { o.LoginPerMinute = 3; o.AuthPerMinute = 2; o.ApiPerMinute = 5; })));
        using var client = limited.CreateClient();
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
            statuses.Add((await client.PostAsJsonAsync("/api/v1/auth/login", new { email = "flood@example.com", password = "wrong-password-1" })).StatusCode);
        Assert.Equal([HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.TooManyRequests], statuses);
        var rejected = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = "flood@example.com", password = "wrong-password-1" });
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.True(rejected.Headers.RetryAfter is not null, "429 responses tell the client when to retry.");

        await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email = "a@example.com" });
        await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email = "a@example.com" });
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email = "a@example.com" })).StatusCode);

        // General API traffic is limited per person; health probes never are.
        var owner = await fixture.OnboardAsync("rate-api");
        using var api = limited.CreateClient();
        api.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", owner.Token);
        var codes = new List<HttpStatusCode>();
        for (var i = 0; i < 6; i++) codes.Add((await api.GetAsync("/api/v1/customers")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, codes[^1]);
        Assert.Equal(HttpStatusCode.OK, (await api.GetAsync("/health/live")).StatusCode);
    }

    [Fact]
    public async Task ResponsesCarrySecurityHeadersAndErrorsHideInternals()
    {
        using var client = fixture.Client();
        using var api = await client.GetAsync("/api/v1/customers");
        Assert.Equal(HttpStatusCode.Unauthorized, api.StatusCode);
        Assert.Equal("nosniff", api.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", api.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("no-referrer", api.Headers.GetValues("Referrer-Policy").Single());
        Assert.Contains("default-src 'none'", api.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
        Assert.Equal("no-store", api.Headers.CacheControl!.ToString());

        // A malformed body gets a validation problem, never a stack trace.
        var owner = await fixture.OnboardAsync("headers");
        using var signedIn = fixture.Client(owner.Token);
        using var bad = await signedIn.PostAsync("/api/v1/customers", new StringContent("{not json", System.Text.Encoding.UTF8, "application/json"));
        var body = await bad.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.DoesNotContain("   at ", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Exception", body, StringComparison.Ordinal);

        // CORS only answers configured origins.
        using var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/v1/customers");
        preflight.Headers.Add("Origin", "https://evil.example");
        preflight.Headers.Add("Access-Control-Request-Method", "GET");
        using var cors = await client.SendAsync(preflight);
        Assert.False(cors.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public void ProductionConfigurationRefusesDevelopmentSecrets()
    {
        var unsafeSettings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:SigningKey"] = "development-only-signing-key-change-me-123456789",
            ["ConnectionStrings:VyaparDatabase"] = "Host=db;Username=vyapar;Password=vyapar_local_only",
            ["Cors:AllowedOrigins:0"] = "http://localhost:4200",
            ["AllowedHosts"] = "*",
            ["Email:Provider"] = "Smtp",
        }).Build();
        Assert.Equal(5, SecurityHardening.ProductionConfigurationProblems(unsafeSettings).Count);

        var safe = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:SigningKey"] = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48)),
            ["ConnectionStrings:VyaparDatabase"] = "Host=db;Username=vyapar_app;Password=from-secret-store",
            ["Cors:AllowedOrigins:0"] = "https://app.example.com",
            ["AllowedHosts"] = "app.example.com;localhost",
            ["Email:Provider"] = "Smtp",
            ["App:PublicUrl"] = "https://app.example.com",
        }).Build();
        Assert.Empty(SecurityHardening.ProductionConfigurationProblems(safe));
    }

    [Fact]
    public async Task ProductionStartRefusesUnsafeSettingsAndRolesThatBypassRowLevelSecurity()
    {
        await using var production = fixture.Factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production"));
        var error = Assert.ThrowsAny<Exception>(() => production.CreateClient());
        var messages = string.Join(" | ", Flatten(error).Select(e => e.Message));
        Assert.Contains("Jwt:SigningKey", messages, StringComparison.Ordinal);

        // The owner/superuser connection used by migrations would skip RLS; the application role does not.
        await using (var admin = new Npgsql.NpgsqlConnection(ApiTestFixture.Connection))
        {
            await admin.OpenAsync();
            var privileged = (bool)(await new Npgsql.NpgsqlCommand("SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = current_user", admin).ExecuteScalarAsync())!;
            if (privileged)
                Assert.Contains("BYPASSRLS", await DatabaseRoleGuard.FindProblemAsync(ApiTestFixture.Connection, CancellationToken.None), StringComparison.Ordinal);
        }

        Assert.Null(await DatabaseRoleGuard.FindProblemAsync(ApiTestFixture.AppConnectionString, CancellationToken.None));
    }

    [Fact]
    public async Task EveryTenantTableIsProtectedByForcedRowLevelSecurity()
    {
        await using var connection = new Npgsql.NpgsqlConnection(ApiTestFixture.Connection);
        await connection.OpenAsync();
        // Tables with a tenant_id column that are deliberately outside RLS, and why:
        // refresh_tokens and push_subscriptions belong to a person (used before a business is chosen, or across
        // businesses) and are only ever read by user id or token hash; outbox_messages is only reached through
        // SECURITY DEFINER functions by the worker (RLS is enabled, not forced, for the owner functions).
        var allowed = new[] { "outbox_messages", "push_subscriptions", "refresh_tokens" };
        await using var command = new Npgsql.NpgsqlCommand("""
            SELECT c.relname FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'public' AND c.relkind = 'r'
              AND EXISTS (SELECT 1 FROM information_schema.columns k WHERE k.table_schema = 'public' AND k.table_name = c.relname AND k.column_name = 'tenant_id')
              AND NOT (c.relrowsecurity AND c.relforcerowsecurity)
            ORDER BY 1
            """, connection);
        var unprotected = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync())
            while (await reader.ReadAsync()) unprotected.Add(reader.GetString(0));
        Assert.Equal(allowed, unprotected);
    }

    // ---- helpers ----

    private static IEnumerable<Exception> Flatten(Exception error)
    {
        for (Exception? e = error; e is not null; e = e.InnerException) yield return e;
    }

    private static async Task<string> UserWithPasswordAsync(string label)
    {
        var user = new User { Email = $"{label}-{Guid.NewGuid():N}@example.com", FullName = label };
        var hash = new PasswordHasher<User>().HashPassword(user, Password);
        await ApiTestFixture.ExecuteAsync($"INSERT INTO users(user_id,email,full_name,password_hash,is_email_verified,is_mobile_verified,is_active,created_at,updated_at) VALUES('{user.UserId}','{user.Email}','{label}','{hash}',true,false,true,now(),now())");
        return user.Email;
    }

    private static async Task<string> LoginAsync(HttpClient client, string email)
    {
        using var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = Password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return RefreshCookie(response) ?? throw new InvalidOperationException("No refresh cookie.");
    }

    /// <summary>Refreshes with the given token; returns the rotated token, or null when the server refused.</summary>
    private static async Task<string?> RefreshAsync(HttpClient client, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
        request.Headers.Add("Cookie", $"{RefreshTokenCookie.Name}={token}");
        using var response = await client.SendAsync(request);
        return response.StatusCode == HttpStatusCode.OK ? RefreshCookie(response) : null;
    }

    private static string? RefreshCookie(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out var cookies)) return null;
        var cookie = cookies.FirstOrDefault(c => c.StartsWith(RefreshTokenCookie.Name + "=", StringComparison.Ordinal));
        if (cookie is null) return null;
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        return cookie[(RefreshTokenCookie.Name.Length + 1)..cookie.IndexOf(';', StringComparison.Ordinal)];
    }
}
#pragma warning restore CA1861
