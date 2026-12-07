using Vyapar.Domain.Entities.Authorization;
using Vyapar.Domain.Entities.Shops;
using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Application.Shops;

/// <summary>Tenant-scoped shop persistence. Every query is limited to the current tenant.</summary>
public interface IShopRepository
{
    Task<List<Shop>> ListAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<Shop?> GetAsync(Guid shopId, bool includeSettings, CancellationToken cancellationToken);

    Task<Shop?> GetDefaultAsync(CancellationToken cancellationToken);

    Task<bool> AnyAsync(CancellationToken cancellationToken);

    Task<Tenant?> GetCurrentTenantAsync(CancellationToken cancellationToken);

    void Add(Shop shop);

    void AddSettings(ShopSetting settings);

    /// <summary>Stages a new business: tenant, owner membership, owner role and its first (default) shop.</summary>
    void AddOwnerOnboarding(Tenant tenant, TenantUser membership, UserRole ownerRole, Shop shop);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
