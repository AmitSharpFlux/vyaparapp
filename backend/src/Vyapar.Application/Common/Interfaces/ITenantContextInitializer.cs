namespace Vyapar.Application.Common.Interfaces;

public interface ITenantContextInitializer
{
    void Initialize(Guid tenantId, Guid userId, Guid shopId);
}
