using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Users;

public sealed class User
{
    public Guid UserId { get; set; } = Guid.CreateVersion7();
    public string? FullName { get; set; }
    public string? Email { get; set; }
    public string? MobileNumber { get; set; }
    public string? PasswordHash { get; set; }
    public bool IsEmailVerified { get; set; }
    public bool IsMobileVerified { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public ICollection<TenantUser> TenantUsers { get; } = [];
}
