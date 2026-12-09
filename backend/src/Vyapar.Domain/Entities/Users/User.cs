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

    /// <summary>Interface language (<c>en</c>, <c>hi</c>, <c>mr</c>); also the language of the user's notifications.</summary>
    public string PreferredLanguage { get; set; } = "en";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public ICollection<TenantUser> TenantUsers { get; } = [];
}

/// <summary>Languages the application is translated into. Adding one: add it here, to the frontend's language list and translation file, and to the notification templates.</summary>
public static class UserLanguages
{
    public const string English = "en";
    public const string Hindi = "hi";
    public const string Marathi = "mr";

    public static readonly IReadOnlyList<string> All = [English, Hindi, Marathi];

    public static string Normalize(string? language) =>
        language is not null && All.Contains(language) ? language : English;
}
