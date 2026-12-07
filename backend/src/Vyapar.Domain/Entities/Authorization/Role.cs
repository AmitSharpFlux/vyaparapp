namespace Vyapar.Domain.Entities.Authorization;
public sealed class Role{public Guid RoleId{get;set;}=Guid.CreateVersion7();public required string RoleCode{get;set;}public required string RoleName{get;set;}public bool IsSystemRole{get;set;}=true;public bool IsActive{get;set;}=true;public DateTimeOffset CreatedAt{get;set;}=DateTimeOffset.UtcNow;}
