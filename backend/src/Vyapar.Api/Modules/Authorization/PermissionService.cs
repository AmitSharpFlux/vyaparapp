using Microsoft.EntityFrameworkCore;using Vyapar.Infrastructure.Persistence;
namespace Vyapar.Api.Modules.Authorization;
public sealed class PermissionService(VyaparDbContext db){public Task<List<string>> GetAsync(Guid userId,Guid tenantId,CancellationToken ct)=>db.UserRoles.IgnoreQueryFilters().Where(x=>x.UserId==userId&&x.TenantId==tenantId).Join(db.RolePermissions,x=>x.RoleId,x=>x.RoleId,(x,rp)=>rp).Join(db.Permissions,x=>x.PermissionId,x=>x.PermissionId,(x,p)=>p.PermissionCode).Distinct().Order().ToListAsync(ct);}
