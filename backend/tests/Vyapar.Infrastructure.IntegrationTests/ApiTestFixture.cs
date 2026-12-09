using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Vyapar.Api.Modules.Authentication;
using Vyapar.Domain.Entities.Users;
using Vyapar.Infrastructure.Persistence;

namespace Vyapar.Infrastructure.IntegrationTests;

/// <summary>Runs the real API pipeline (JWT, tenant middleware, EF filters, PostgreSQL RLS) against a disposable database.</summary>
public sealed class ApiTestFixture : IAsyncLifetime
{
    private const string Database = "vyapar_api_tests";
    public static string Connection => TestDatabase.For(Database);
    internal static string AppConnectionString => TestDatabase.AsApplicationRole(Database);
    public string StorageRoot { get; } = Path.Combine(Path.GetTempPath(), "vyapar-api-tests-storage-" + Guid.NewGuid().ToString("N"));
    public WebApplicationFactory<Program> Factory { get; private set; } = null!;

    public RecordingPushSender Push { get; } = new();

    public async Task InitializeAsync()
    {
        await using (var admin = new NpgsqlConnection(TestDatabase.For("postgres")))
        {
            await admin.OpenAsync();
            await new NpgsqlCommand($"DROP DATABASE IF EXISTS {Database} WITH (FORCE);CREATE DATABASE {Database};", admin).ExecuteNonQueryAsync();
            NpgsqlConnection.ClearAllPools();
        }

        await using (var db = new VyaparDbContext(new DbContextOptionsBuilder<VyaparDbContext>().UseNpgsql(Connection).Options, new TenantContext()))
        {
            await db.Database.MigrateAsync();
        }

        // The API runs as a non-superuser role so PostgreSQL row-level security is enforced, as in production.
        await ExecuteAsync("""
            DO $$BEGIN
              IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'vyapar_app_test') THEN
                CREATE ROLE vyapar_app_test LOGIN PASSWORD 'app_local_only' NOSUPERUSER NOBYPASSRLS;
              END IF;
            END$$;
            GRANT USAGE ON SCHEMA public TO vyapar_app_test;
            GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO vyapar_app_test;
            """);
        Environment.SetEnvironmentVariable("ConnectionStrings__VyaparDatabase", AppConnectionString);
        Environment.SetEnvironmentVariable("Redis__Configuration", "localhost:56379,abortConnect=false,connectTimeout=500,syncTimeout=500");
        Environment.SetEnvironmentVariable("FileStorage__LocalRootPath", StorageRoot);
        Environment.SetEnvironmentVariable("FileStorage__PublicBaseUrl", "http://localhost/media");
        // Reports queue exports above 3 rows so the background path is exercised with small data.
        Environment.SetEnvironmentVariable("Reports__SyncExportRows", "3");

        // An in-process distributed cache stands in for Redis so dashboard caching is really exercised.
        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IDistributedCache>();
            services.AddDistributedMemoryCache();
            // Push goes to a recorder instead of Firebase, so tests can see what would have been sent.
            services.RemoveAll<Vyapar.Application.Notifications.IPushSender>();
            services.AddSingleton<Vyapar.Application.Notifications.IPushSender>(Push);
            // Every test signs in from the same (unknown) address: keep sign-in limits out of the way here.
            // SecurityHardeningTests checks the limits on a separate server.
            services.Configure<Vyapar.Api.Configuration.SecurityOptions>(o => { o.LoginPerMinute = 10_000; o.AuthPerMinute = 10_000; });
        }));
    }

    public async Task DisposeAsync()
    {
        await Factory.DisposeAsync();
        if (Directory.Exists(StorageRoot))
        {
            Directory.Delete(StorageRoot, recursive: true);
        }
    }

#pragma warning disable CA1822 // instance members keep call sites on the fixture
    public async Task<User> CreateUserAsync(string label)
    {
        var user = new User { Email = $"{label}-{Guid.NewGuid():N}@example.com", FullName = label };
        await ExecuteAsync($"INSERT INTO users(user_id,email,full_name,is_email_verified,is_mobile_verified,is_active,created_at,updated_at) VALUES('{user.UserId}','{user.Email}','{label}',true,false,true,now(),now())");
        return user;
    }

    /// <summary>Adds an existing user to a business with a seeded role (no invitation flow exists yet).</summary>
    public Task AddMemberAsync(Guid tenantId, Guid userId, string roleCode) => ExecuteAsync(
        $"INSERT INTO tenant_users(tenant_user_id,tenant_id,user_id,membership_status,joined_at,created_at) VALUES(gen_random_uuid(),'{tenantId}','{userId}','active',now(),now());" +
        $"INSERT INTO user_roles(user_role_id,tenant_id,user_id,role_id,created_at) SELECT gen_random_uuid(),'{tenantId}','{userId}',role_id,now() FROM roles WHERE role_code='{roleCode}';");

#pragma warning restore CA1822

    /// <summary>Registers a new owner and business through the API; returns a session scoped to its default shop.</summary>
    public async Task<OnboardedOwner> OnboardAsync(string label)
    {
        var owner = await CreateUserAsync(label);
        using var client = Client(Token(owner));
        var registered = await ApiJson.ReadAsync(await client.PostAsJsonAsync("/api/v1/shops/register", ShopTestData.Create()), HttpStatusCode.Created);
        var session = registered["session"]!;
        return new OnboardedOwner(owner, session["accessToken"]!.GetValue<string>(), registered["shop"]!["shopId"]!.GetValue<Guid>(), session["activeTenantId"]!.GetValue<Guid>());
    }

    public HttpClient Client(string? token = null)
    {
        var client = Factory.CreateClient();
        if (token is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return client;
    }

    public string Token(User user, Guid? tenantId = null, Guid? shopId = null)
    {
        using var scope = Factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<JwtTokenService>().Create(user, tenantId, shopId).Token;
    }

    public static async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(Connection);
        await connection.OpenAsync();
        await new NpgsqlCommand(sql, connection).ExecuteNonQueryAsync();
    }
}

public sealed record OnboardedOwner(User Owner, string Token, Guid ShopId, Guid TenantId);

/// <summary>JSON helpers for HTTP integration tests.</summary>
internal static class ApiJson
{
    public static async Task<JsonNode> GetAsync(HttpClient client, string url) => await ReadAsync(await client.GetAsync(url), HttpStatusCode.OK);

    public static async Task<JsonArray> GetArrayAsync(HttpClient client, string url) => (await GetAsync(client, url)).AsArray();

    public static async Task<JsonNode> ReadAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"Expected {expected} but got {response.StatusCode}: {body} {response.Headers.WwwAuthenticate}");
        return JsonNode.Parse(body, documentOptions: new JsonDocumentOptions()) ?? throw new InvalidOperationException("Empty body");
    }
}

/// <summary>Multipart upload helpers for HTTP integration tests.</summary>
internal static class ApiTestFiles
{
    public static MultipartFormDataContent File(byte[] bytes, string fileName, string contentType)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        return new MultipartFormDataContent { { file, "file", fileName } };
    }
}

/// <summary>All HTTP test classes share one API host and database.</summary>
[CollectionDefinition(Name)]
public sealed class ApiTestGroup : ICollectionFixture<ApiTestFixture>
{
    public const string Name = "api";
}

/// <summary>Records push messages. Tokens starting with <c>gone-</c> are reported invalid, <c>flaky-</c> fail.</summary>
public sealed class RecordingPushSender : Vyapar.Application.Notifications.IPushSender
{
    private readonly System.Collections.Concurrent.ConcurrentQueue<Vyapar.Application.Notifications.PushMessage> sent = new();

    public bool IsEnabled => true;

    public IReadOnlyList<Vyapar.Application.Notifications.PushMessage> Sent => sent.ToList();

    public Task<Vyapar.Application.Notifications.PushSendOutcome> SendAsync(Vyapar.Application.Notifications.PushMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (message.Token.StartsWith("gone-", StringComparison.Ordinal)) return Task.FromResult(Vyapar.Application.Notifications.PushSendOutcome.InvalidToken);
        if (message.Token.StartsWith("flaky-", StringComparison.Ordinal)) return Task.FromResult(Vyapar.Application.Notifications.PushSendOutcome.Failed);
        sent.Enqueue(message);
        return Task.FromResult(Vyapar.Application.Notifications.PushSendOutcome.Sent);
    }
}
