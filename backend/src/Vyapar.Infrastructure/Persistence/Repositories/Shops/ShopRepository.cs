using Microsoft.EntityFrameworkCore;
using Vyapar.Application.Shops;
using Vyapar.Domain.Entities.Authorization;
using Vyapar.Domain.Entities.Shops;
using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Infrastructure.Persistence.Repositories.Shops;

/// <summary>
/// Shop persistence. Tenant scoping comes from the DbContext global query filters, the
/// cross-tenant write guard in <see cref="VyaparDbContext"/> and PostgreSQL RLS; queries here
/// never accept a tenant id from the caller.
/// </summary>
public sealed class ShopRepository(VyaparDbContext db) : IShopRepository
{
    public Task<List<Shop>> ListAsync(bool includeInactive, CancellationToken cancellationToken) =>
        db.Shops
            .Where(shop => includeInactive || shop.IsActive)
            .OrderByDescending(shop => shop.IsDefault)
            .ThenBy(shop => shop.ShopName)
            .ToListAsync(cancellationToken);

    public Task<Shop?> GetAsync(Guid shopId, bool includeSettings, CancellationToken cancellationToken)
    {
        var query = db.Shops.AsQueryable();
        if (includeSettings)
        {
            query = query.Include(shop => shop.Setting);
        }

        return query.SingleOrDefaultAsync(shop => shop.ShopId == shopId, cancellationToken);
    }

    public Task<Shop?> GetDefaultAsync(CancellationToken cancellationToken) =>
        db.Shops.SingleOrDefaultAsync(shop => shop.IsDefault, cancellationToken);

    public Task<bool> AnyAsync(CancellationToken cancellationToken) => db.Shops.AnyAsync(cancellationToken);

    public Task<Tenant?> GetCurrentTenantAsync(CancellationToken cancellationToken) =>
        db.Tenants.SingleOrDefaultAsync(cancellationToken);

    public void Add(Shop shop) => db.Shops.Add(shop);

    public void AddSettings(ShopSetting settings) => db.ShopSettings.Add(settings);

    public void AddOwnerOnboarding(Tenant tenant, TenantUser membership, UserRole ownerRole, Shop shop)
    {
        db.Tenants.Add(tenant);
        db.TenantUsers.Add(membership);
        db.UserRoles.Add(ownerRole);
        db.Shops.Add(shop);
        if (shop.Setting is not null)
        {
            db.ShopSettings.Add(shop.Setting);
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
