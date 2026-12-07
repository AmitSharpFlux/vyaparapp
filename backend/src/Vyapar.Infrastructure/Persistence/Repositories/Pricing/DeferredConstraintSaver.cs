using Microsoft.EntityFrameworkCore;
using Npgsql;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Infrastructure.Persistence.Repositories.Products;

namespace Vyapar.Infrastructure.Persistence.Repositories.Pricing;

/// <summary>
/// Saves with deferrable overlap (exclusion) constraints deferred to the end of the save: replacing a date range
/// shortens one row and inserts another, and EF may send the insert first. The constraints are then checked at
/// once, so an overlap fails this request (409) rather than the transaction commit.
/// </summary>
internal static class DeferredConstraintSaver
{
    public static async Task SaveAsync(VyaparDbContext db, IReadOnlyDictionary<string, (string Message, string Code)> constraints, CancellationToken cancellationToken)
    {
        // Constraint names come from fixed internal tables, never from user input.
        var names = string.Join(", ", constraints.Keys);
        var defer = "SET CONSTRAINTS " + names + " DEFERRED";
        var check = "SET CONSTRAINTS " + names + " IMMEDIATE";
        var inTransaction = db.Database.CurrentTransaction is not null;
        if (inTransaction)
        {
            await db.Database.ExecuteSqlRawAsync(defer, cancellationToken);
        }

        try
        {
            await CatalogueChangeSaver.SaveAsync(db, cancellationToken);
            if (inTransaction)
            {
                await db.Database.ExecuteSqlRawAsync(check, cancellationToken);
            }
        }
        catch (Exception ex) when (Find(ex) is { SqlState: PostgresErrorCodes.ExclusionViolation } pg && pg.ConstraintName is not null && constraints.TryGetValue(pg.ConstraintName, out var rule))
        {
            throw new BusinessRuleViolationException(rule.Message, rule.Code);
        }
    }

    private static PostgresException? Find(Exception ex) => ex as PostgresException ?? ex.InnerException as PostgresException;
}
