namespace Vyapar.Domain.Entities.Tenants;

public interface ITenantOwnedEntity
{
    Guid TenantId { get; set; }
}
