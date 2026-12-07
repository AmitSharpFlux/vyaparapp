namespace Vyapar.Domain.Entities.Authentication;
public sealed class EmailVerificationToken{public Guid EmailVerificationTokenId{get;set;}=Guid.CreateVersion7();public Guid UserId{get;set;}public required string TokenHash{get;set;}public DateTimeOffset ExpiresAt{get;set;}public DateTimeOffset CreatedAt{get;set;}=DateTimeOffset.UtcNow;public DateTimeOffset? UsedAt{get;set;}}
