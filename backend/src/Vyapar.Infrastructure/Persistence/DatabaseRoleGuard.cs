using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Vyapar.Infrastructure.Persistence;

/// <summary>
/// Tenant isolation relies on PostgreSQL row-level security, which superusers and BYPASSRLS roles skip. Outside
/// Development the API and the worker refuse to start with such a role: they must connect as the application role
/// created by <c>database/roles/create-app-role.sql</c>. Migrations run separately as the owner role.
/// </summary>
public static class DatabaseRoleGuard
{
    public const string AllowSetting = "Database:AllowPrivilegedRole";

    public static async Task EnsureRowLevelSecurityAppliesAsync(IConfiguration configuration, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (configuration.GetValue<bool>(AllowSetting)) return;
        var connectionString = configuration.GetConnectionString("VyaparDatabase")
            ?? throw new InvalidOperationException("ConnectionStrings:VyaparDatabase is required.");
        var problem = await FindProblemAsync(connectionString, cancellationToken);
        if (problem is not null) throw new InvalidOperationException(problem);
    }

    /// <summary>Returns why the connected role would bypass row-level security, or null when it is safe.</summary>
    public static async Task<string?> FindProblemAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("SELECT current_user::text, rolsuper, rolbypassrls FROM pg_roles WHERE rolname = current_user", connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) return "The database role could not be checked.";
        var role = reader.GetString(0);
        if (reader.GetBoolean(1) || reader.GetBoolean(2))
            return $"The database role '{role}' is a superuser or has BYPASSRLS, so row-level security (tenant isolation) would not apply. Connect as the application role (database/roles/create-app-role.sql), or set {AllowSetting}=true only for a deliberate maintenance run.";
        return null;
    }
}
