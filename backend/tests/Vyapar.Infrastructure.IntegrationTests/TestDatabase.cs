using Npgsql;

namespace Vyapar.Infrastructure.IntegrationTests;

/// <summary>
/// Where the integration tests find PostgreSQL. By default the local Docker database (localhost:55432, the
/// documented local-only credentials). Any server can be used instead:
///   VYAPAR_TEST_POSTGRES_CONNECTION  full admin connection string (a role that may create databases and roles), or
///   VYAPAR_TEST_POSTGRES_PORT        only a different port with the default credentials.
/// Each test class creates and drops its own database on that server; nothing else is touched.
/// </summary>
public static class TestDatabase
{
    private static readonly string Admin = Environment.GetEnvironmentVariable("VYAPAR_TEST_POSTGRES_CONNECTION")
        ?? $"Host=localhost;Port={Environment.GetEnvironmentVariable("VYAPAR_TEST_POSTGRES_PORT") ?? "55432"};Username=vyapar;Password=vyapar_local_only";

    /// <summary>The admin connection string pointed at <paramref name="database"/>.</summary>
    public static string For(string database) => new NpgsqlConnectionStringBuilder(Admin) { Database = database }.ConnectionString;

    /// <summary>The same server and database, as the non-superuser application role (row-level security applies).</summary>
    public static string AsApplicationRole(string database) =>
        new NpgsqlConnectionStringBuilder(Admin) { Database = database, Username = "vyapar_app_test", Password = "app_local_only" }.ConnectionString;
}
