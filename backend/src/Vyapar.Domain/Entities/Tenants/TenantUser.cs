using Vyapar.Domain.Entities.Users;

namespace Vyapar.Domain.Entities.Tenants;

public sealed class TenantUser : ITenantOwnedEntity
{
    public Guid TenantUserId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public string MembershipStatus { get; set; } = "active";
    public DateTimeOffset JoinedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Tenant Tenant { get; set; } = null!;
    public User User { get; set; } = null!;
}

