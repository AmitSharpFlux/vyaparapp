using Vyapar.Application.Common.Interfaces;

namespace Vyapar.Infrastructure.Persistence;

public sealed class TenantContext : ITenantContext, ITenantContextInitializer
{
    public Guid? CurrentTenantId { get; private set; }
    public Guid? CurrentUserId { get; private set; }
    public Guid? CurrentShopId { get; private set; }
    public bool IsTenantResolved => CurrentTenantId.HasValue && CurrentUserId.HasValue && CurrentShopId.HasValue;

    public void Initialize(Guid tenantId, Guid userId, Guid shopId)
    {
        if (IsTenantResolved) throw new InvalidOperationException();
        (CurrentTenantId, CurrentUserId, CurrentShopId) = (tenantId, userId, shopId);
    }
}
