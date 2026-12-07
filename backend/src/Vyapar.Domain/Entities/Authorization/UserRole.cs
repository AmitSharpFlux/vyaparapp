using Vyapar.Domain.Entities.Tenants;
namespace Vyapar.Domain.Entities.Authorization;
public sealed class UserRole:ITenantOwnedEntity{public Guid UserRoleId{get;set;}=Guid.CreateVersion7();public Guid TenantId{get;set;}public Guid UserId{get;set;}public Guid RoleId{get;set;}public DateTimeOffset CreatedAt{get;set;}=DateTimeOffset.UtcNow;}
