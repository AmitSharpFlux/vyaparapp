using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Staff;

/// <summary>A person who can sign in to the business, with their role in it.</summary>
public sealed record StaffMemberResponse(
    Guid UserId,
    string FullName,
    string Email,
    string? MobileNumber,
    Guid? RoleId,
    string? RoleName,
    string MembershipStatus,
    DateTimeOffset JoinedAt,
    bool IsCurrentUser);

/// <summary>A role that can be given to staff.</summary>
public sealed record StaffRoleResponse(Guid RoleId, string RoleCode, string RoleName);

/// <summary>
/// Adds someone to the business. A new email creates the sign-in with <see cref="Password"/>; an email that already
/// has a sign-in (for another business, or a former member) is linked with its existing password.
/// </summary>
public sealed class AddStaffMemberRequest
{
    [Required, EmailAddress, MaxLength(254)] public string Email { get; init; } = string.Empty;
    [Required, MaxLength(200)] public string FullName { get; init; } = string.Empty;
    [MaxLength(20)] public string? MobileNumber { get; init; }
    public Guid RoleId { get; init; }

    /// <summary>Initial password for a new sign-in (at least 10 characters). Ignored for an existing sign-in.</summary>
    [MaxLength(200)] public string? Password { get; init; }
}

public sealed class ChangeStaffRoleRequest
{
    public Guid RoleId { get; init; }
}

public sealed class SetStaffStatusRequest
{
    public bool IsActive { get; init; }
}
