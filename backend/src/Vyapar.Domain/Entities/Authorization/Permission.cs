#pragma warning disable CA1711
namespace Vyapar.Domain.Entities.Authorization;
public sealed class Permission{public Guid PermissionId{get;set;}=Guid.CreateVersion7();public required string PermissionCode{get;set;}public required string PermissionName{get;set;}public DateTimeOffset CreatedAt{get;set;}=DateTimeOffset.UtcNow;}

