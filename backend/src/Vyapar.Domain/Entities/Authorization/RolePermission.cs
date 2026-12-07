#pragma warning disable CA1711
namespace Vyapar.Domain.Entities.Authorization;
public sealed class RolePermission{public Guid RolePermissionId{get;set;}=Guid.CreateVersion7();public Guid RoleId{get;set;}public Guid PermissionId{get;set;}}

