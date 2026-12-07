using Microsoft.EntityFrameworkCore;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Infrastructure.Persistence;

namespace Vyapar.Api.Middleware;

/// <summary>
/// Resolves tenant, user and active shop for authenticated requests that carry a <c>tenant_id</c> claim.
/// The tenant is trusted only after an active membership is confirmed. The active shop is taken from the
/// <c>shop_id</c> claim when that shop is still active in the tenant; otherwise the default shop is used.
/// </summary>
public sealed class TenantResolutionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext http, ICurrentUserService currentUser, ITenantContextInitializer initializer, VyaparDbContext db)
    {
        if (!currentUser.IsAuthenticated)
        {
            await next(http);
            return;
        }

        if (currentUser.CurrentUserId is not Guid userId)
        {
            throw new UnauthorizedAccessException();
        }

        if (!Guid.TryParse(http.User.FindFirst("tenant_id")?.Value, out var requestedTenantId))
        {
            await next(http);
            return;
        }

        var requestedShopId = Guid.TryParse(http.User.FindFirst("shop_id")?.Value, out var shopClaim) ? shopClaim : Guid.Empty;
        var ct = http.RequestAborted;

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.current_user_id',{userId.ToString()},true)", ct);

        var isMember = await db.TenantUsers.IgnoreQueryFilters()
            .AnyAsync(x => x.UserId == userId && x.TenantId == requestedTenantId && x.MembershipStatus == "active", ct);
        if (!isMember)
        {
            throw new UnauthorizedAccessException("No active tenant membership.");
        }

        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.current_tenant_id',{requestedTenantId.ToString()},true)", ct);
        var shopId = await db.Shops.IgnoreQueryFilters()
            .Where(s => s.TenantId == requestedTenantId && s.IsActive)
            .OrderByDescending(s => s.ShopId == requestedShopId)
            .ThenByDescending(s => s.IsDefault)
            .ThenBy(s => s.CreatedAt)
            .Select(s => (Guid?)s.ShopId)
            .FirstOrDefaultAsync(ct)
            ?? throw new UnauthorizedAccessException("The business has no active shop.");

        initializer.Initialize(requestedTenantId, userId, shopId);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.current_shop_id',{shopId.ToString()},true)", ct);
        await next(http);
        await transaction.CommitAsync(ct);
    }
}
