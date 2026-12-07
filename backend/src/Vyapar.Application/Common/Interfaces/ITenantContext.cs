namespace Vyapar.Application.Common.Interfaces;

public interface ITenantContext
{
    Guid? CurrentTenantId { get; }
    Guid? CurrentUserId { get; }
    Guid? CurrentShopId { get; }
    bool IsTenantResolved { get; }
}
