using Microsoft.EntityFrameworkCore;
using Vyapar.Api.Modules.Authentication;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Domain.Entities.Authorization;
using Vyapar.Domain.Entities.Tenants;
using Vyapar.Domain.Entities.Users;
using Vyapar.Infrastructure.Persistence;

namespace Vyapar.Api.Modules.Staff;

/// <summary>
/// Staff of the current business: who can sign in and with which role. Each member holds one role per business.
/// Deactivating ends the membership's sessions for this business only; the person's sign-in keeps working for any
/// other business they belong to. A business always keeps at least one active owner.
/// </summary>
public sealed class StaffService(VyaparDbContext db, PermissionGuard guard, ITenantContext tenant, PasswordService passwords)
{
    private const string Active = "active";
    private const string Inactive = "inactive";
    private const int MinimumPasswordLength = 10;

    public async Task<IReadOnlyList<StaffRoleResponse>> RolesAsync(CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.UsersManage, ct);
        return await AssignableRoles()
            .OrderBy(x => x.RoleCode == "shop_owner" ? 0 : 1).ThenBy(x => x.RoleName)
            .Select(x => new StaffRoleResponse(x.RoleId, x.RoleCode, x.RoleName))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<StaffMemberResponse>> ListAsync(CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.UsersManage, ct);
        var (tenantId, currentUserId) = Scope();
        var rows = await db.TenantUsers
            .Where(x => x.TenantId == tenantId)
            .Select(x => new
            {
                x.UserId,
                x.User.FullName,
                x.User.Email,
                x.User.MobileNumber,
                x.MembershipStatus,
                x.JoinedAt,
                Role = db.UserRoles.Where(r => r.TenantId == tenantId && r.UserId == x.UserId)
                    .Join(db.Roles, r => r.RoleId, r => r.RoleId, (_, role) => new { role.RoleId, role.RoleName })
                    .OrderBy(r => r.RoleName).FirstOrDefault(),
            })
            .ToListAsync(ct);
        return rows
            .OrderBy(x => x.MembershipStatus == Active ? 0 : 1).ThenBy(x => x.FullName ?? x.Email)
            .Select(x => new StaffMemberResponse(x.UserId, x.FullName ?? string.Empty, x.Email ?? string.Empty, x.MobileNumber,
                x.Role?.RoleId, x.Role?.RoleName, x.MembershipStatus, x.JoinedAt, x.UserId == currentUserId))
            .ToList();
    }

    public async Task<StaffMemberResponse> AddAsync(AddStaffMemberRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.UsersManage, ct);
        var (tenantId, _) = Scope();
        await RequireAssignableAsync(request.RoleId, ct);
        var email = request.Email.Trim().ToLowerInvariant();

        var user = await db.Users.SingleOrDefaultAsync(x => x.Email == email, ct);
        if (user is null)
        {
            if (string.IsNullOrEmpty(request.Password) || request.Password.Length < MinimumPasswordLength)
            {
                throw new RequestValidationException(nameof(request.Password), $"Set a password of at least {MinimumPasswordLength} characters for the new sign-in.");
            }

            user = new User { Email = email, FullName = request.FullName.Trim(), MobileNumber = Clean(request.MobileNumber) };
            user.PasswordHash = passwords.Hash(user, request.Password);
            db.Users.Add(user);
        }
        else if (!user.IsActive)
        {
            throw new BusinessRuleViolationException("This sign-in has been disabled. Ask support to restore it before adding it.", "user_disabled");
        }

        var membership = await db.TenantUsers.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.UserId == user.UserId, ct);
        if (membership is { MembershipStatus: Active })
        {
            throw new BusinessRuleViolationException("This person is already a member of the business.", "already_member");
        }

        if (membership is null)
        {
            db.TenantUsers.Add(new TenantUser { TenantId = tenantId, UserId = user.UserId, MembershipStatus = Active });
        }
        else
        {
            membership.MembershipStatus = Active;
            membership.JoinedAt = DateTimeOffset.UtcNow;
        }

        await ReplaceRoleAsync(tenantId, user.UserId, request.RoleId, ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(user.UserId, ct);
    }

    public async Task<StaffMemberResponse> ChangeRoleAsync(Guid userId, ChangeStaffRoleRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.UsersManage, ct);
        var (tenantId, currentUserId) = Scope();
        await RequireAssignableAsync(request.RoleId, ct);
        if (userId == currentUserId)
        {
            throw new BusinessRuleViolationException("You cannot change your own role. Ask another owner.", "own_account");
        }

        var membership = await MembershipAsync(tenantId, userId, ct);
        if (membership.MembershipStatus != Active)
        {
            throw new BusinessRuleViolationException("Reactivate this person before changing their role.", "member_inactive");
        }

        if (request.RoleId != SystemRoles.ShopOwnerRoleId)
        {
            await KeepAnotherOwnerAsync(tenantId, userId, ct);
        }

        await ReplaceRoleAsync(tenantId, userId, request.RoleId, ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, ct);
    }

    public async Task<StaffMemberResponse> SetStatusAsync(Guid userId, SetStaffStatusRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.UsersManage, ct);
        var (tenantId, currentUserId) = Scope();
        if (userId == currentUserId)
        {
            throw new BusinessRuleViolationException("You cannot deactivate yourself.", "own_account");
        }

        var membership = await MembershipAsync(tenantId, userId, ct);
        if (request.IsActive)
        {
            membership.MembershipStatus = Active;
        }
        else if (membership.MembershipStatus == Active)
        {
            await KeepAnotherOwnerAsync(tenantId, userId, ct);
            membership.MembershipStatus = Inactive;

            // Their open sessions for this business end now; access tokens are refused at the next request.
            await db.RefreshTokens.Where(x => x.UserId == userId && x.TenantId == tenantId && x.RevokedAt == null)
                .ExecuteUpdateAsync(x => x.SetProperty(t => t.RevokedAt, DateTimeOffset.UtcNow), ct);
        }

        await db.SaveChangesAsync(ct);
        return await GetAsync(userId, ct);
    }

    private async Task<StaffMemberResponse> GetAsync(Guid userId, CancellationToken ct) =>
        (await ListAsync(ct)).Single(x => x.UserId == userId);

    private (Guid TenantId, Guid UserId) Scope() =>
        tenant.CurrentTenantId is Guid tenantId && tenant.CurrentUserId is Guid userId
            ? (tenantId, userId)
            : throw new PermissionDeniedException("Select a business before managing staff.");

    // SaaS administration is a platform role; it is never handed out from a business.
    private IQueryable<Role> AssignableRoles() => db.Roles.Where(x => x.IsActive && x.RoleCode != "saas_admin");

    private async Task RequireAssignableAsync(Guid roleId, CancellationToken ct)
    {
        if (!await AssignableRoles().AnyAsync(x => x.RoleId == roleId, ct))
        {
            throw new RequestValidationException("roleId", "Choose one of the listed roles.");
        }
    }

    private async Task<TenantUser> MembershipAsync(Guid tenantId, Guid userId, CancellationToken ct) =>
        await db.TenantUsers.SingleOrDefaultAsync(x => x.TenantId == tenantId && x.UserId == userId, ct)
        ?? throw new ResourceNotFoundException("Staff member not found.");

    private async Task ReplaceRoleAsync(Guid tenantId, Guid userId, Guid roleId, CancellationToken ct)
    {
        var existing = await db.UserRoles.Where(x => x.TenantId == tenantId && x.UserId == userId).ToListAsync(ct);
        if (existing.Count == 1 && existing[0].RoleId == roleId)
        {
            return;
        }

        db.UserRoles.RemoveRange(existing);
        db.UserRoles.Add(new UserRole { TenantId = tenantId, UserId = userId, RoleId = roleId });
    }

    private async Task KeepAnotherOwnerAsync(Guid tenantId, Guid userId, CancellationToken ct)
    {
        var isOwner = await db.UserRoles.AnyAsync(x => x.TenantId == tenantId && x.UserId == userId && x.RoleId == SystemRoles.ShopOwnerRoleId, ct);
        if (!isOwner)
        {
            return;
        }

        var otherOwners = await db.UserRoles
            .Where(x => x.TenantId == tenantId && x.UserId != userId && x.RoleId == SystemRoles.ShopOwnerRoleId)
            .Join(db.TenantUsers.Where(m => m.TenantId == tenantId && m.MembershipStatus == Active), r => r.UserId, m => m.UserId, (r, _) => r)
            .AnyAsync(ct);
        if (!otherOwners)
        {
            throw new BusinessRuleViolationException("The business must keep at least one active owner.", "last_owner");
        }
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
