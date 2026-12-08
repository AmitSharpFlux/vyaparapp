using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Common.Interfaces;

namespace Vyapar.Api.Modules.Authorization;

/// <summary>Checks the current user's permissions inside the resolved tenant. Results are cached per request.</summary>
public sealed class PermissionGuard(PermissionService permissions, ITenantContext tenant)
{
    private HashSet<string>? granted;

    public async Task<bool> HasAsync(string permissionCode, CancellationToken cancellationToken)
    {
        if (tenant.CurrentTenantId is not Guid tenantId || tenant.CurrentUserId is not Guid userId)
        {
            return false;
        }

        granted ??= [.. await permissions.GetAsync(userId, tenantId, cancellationToken)];
        return granted.Contains(permissionCode);
    }

    public async Task RequireAsync(string permissionCode, CancellationToken cancellationToken)
    {
        if (!tenant.IsTenantResolved)
        {
            throw new PermissionDeniedException("Select a business before performing this action.");
        }

        if (!await HasAsync(permissionCode, cancellationToken))
        {
            throw new PermissionDeniedException($"The '{permissionCode}' permission is required.");
        }
    }

    /// <summary>Requires at least one of the given permissions.</summary>
    public async Task RequireAnyAsync(CancellationToken cancellationToken, params string[] permissionCodes)
    {
        ArgumentNullException.ThrowIfNull(permissionCodes);
        if (!tenant.IsTenantResolved)
        {
            throw new PermissionDeniedException("Select a business before performing this action.");
        }

        foreach (var code in permissionCodes)
        {
            if (await HasAsync(code, cancellationToken)) return;
        }

        throw new PermissionDeniedException($"One of these permissions is required: {string.Join(", ", permissionCodes)}.");
    }
}
