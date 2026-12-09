using Microsoft.EntityFrameworkCore;using Microsoft.Extensions.Options;using Vyapar.Api.Configuration;using Vyapar.Api.Modules.Authentication.DTOs;using Vyapar.Domain.Entities.Authentication;using Vyapar.Domain.Entities.Users;using Vyapar.Infrastructure.Persistence;
namespace Vyapar.Api.Modules.Authentication;
public sealed class AuthenticationService(VyaparDbContext db,PasswordService passwords,JwtTokenService jwt,IOptions<JwtOptions> options,IDevelopmentEmailService emailDelivery)
{
 public async Task<User> RegisterAsync(RegisterUserRequest request,CancellationToken ct){var email=request.Email.Trim().ToLowerInvariant();if(await db.Users.AnyAsync(x=>x.Email==email,ct))throw new InvalidOperationException("Account already exists.");var user=new User{Email=email,FullName=request.FullName.Trim()};user.PasswordHash=passwords.Hash(user,request.Password);db.Users.Add(user);var raw=SecureTokenService.Create();db.EmailVerificationTokens.Add(new EmailVerificationToken{UserId=user.UserId,TokenHash=SecureTokenService.Hash(raw),ExpiresAt=DateTimeOffset.UtcNow.AddHours(24)});await db.SaveChangesAsync(ct);await emailDelivery.SendEmailVerificationAsync(user.Email!,raw,ct);return user;}
 public async Task VerifyEmailAsync(string token,CancellationToken ct){var hash=SecureTokenService.Hash(token);var verification=await db.EmailVerificationTokens.SingleOrDefaultAsync(x=>x.TokenHash==hash&&x.UsedAt==null&&x.ExpiresAt>DateTimeOffset.UtcNow,ct)??throw new InvalidOperationException("Verification token is invalid.");var user=await db.Users.FindAsync([verification.UserId],ct)??throw new InvalidOperationException();user.IsEmailVerified=true;verification.UsedAt=DateTimeOffset.UtcNow;await db.SaveChangesAsync(ct);}
 public async Task<(AuthResponse Response,string Refresh)> LoginAsync(LoginRequest request,CancellationToken ct){var email=request.Email.Trim().ToLowerInvariant();var user=await db.Users.SingleOrDefaultAsync(x=>x.Email==email,ct);if(user is null||user.PasswordHash is null){passwords.VerifyDummy(request.Password);throw new UnauthorizedAccessException("Invalid credentials.");}if(!passwords.Verify(user,user.PasswordHash,request.Password)||!user.IsActive)throw new UnauthorizedAccessException("Invalid credentials.");var tenants=await GetTenantsAsync(user.UserId,ct);return await IssueAsync(user,null,null,tenants,ct);}
 public async Task<(AuthResponse Response,string Refresh)> SelectTenantAsync(Guid userId,Guid tenantId,CancellationToken ct){var tenants=await GetTenantsAsync(userId,ct);var selected=tenants.SingleOrDefault(x=>x.TenantId==tenantId)??throw new UnauthorizedAccessException("Tenant membership is not active.");var shop=selected.Shops.FirstOrDefault(x=>x.IsDefault)??(selected.Shops.Count>0?selected.Shops[0]:throw new InvalidOperationException("No active shop."));var user=await db.Users.FindAsync([userId],ct)??throw new UnauthorizedAccessException();return await IssueAsync(user,tenantId,shop.ShopId,tenants,ct);}
 public async Task<(AuthResponse Response,string Refresh)> SelectShopAsync(Guid userId,Guid tenantId,Guid shopId,CancellationToken ct){var tenants=await GetTenantsAsync(userId,ct);var selected=tenants.SingleOrDefault(x=>x.TenantId==tenantId)??throw new UnauthorizedAccessException();if(!selected.Shops.Any(x=>x.ShopId==shopId))throw new UnauthorizedAccessException("Shop does not belong to tenant.");var user=await db.Users.FindAsync([userId],ct)??throw new UnauthorizedAccessException();return await IssueAsync(user,tenantId,shopId,tenants,ct);}
 /// <summary>
 /// Rotates a refresh token. A token that was already rotated and is presented again after a short grace period (for
 /// two tabs refreshing at once) means it was copied: every session of that user is revoked. A user who was
 /// deactivated, or who lost the business the token was for, gets no new session for it.
 /// </summary>
 public async Task<(AuthResponse Response,string Refresh)> RefreshAsync(string token,CancellationToken ct)
 {
  var hash=SecureTokenService.Hash(token);
  var old=await db.RefreshTokens.SingleOrDefaultAsync(x=>x.TokenHash==hash,ct);
  if(old is null)throw new UnauthorizedAccessException("Refresh token is invalid.");
  if(old.RevokedAt is not null&&old.ReplacedByTokenId is not null&&old.RevokedAt<DateTimeOffset.UtcNow-RotationGracePeriod)
  {
   await RevokeAllAsync(old.UserId,null,ct);
   throw new UnauthorizedAccessException("Refresh token was reused.");
  }
  if(!old.IsActive)throw new UnauthorizedAccessException("Refresh token is invalid.");
  var user=await db.Users.FindAsync([old.UserId],ct)??throw new UnauthorizedAccessException();
  if(!user.IsActive)
  {
   await RevokeAllAsync(user.UserId,null,ct);
   throw new UnauthorizedAccessException("Refresh token is invalid.");
  }
  old.RevokedAt=DateTimeOffset.UtcNow;
  var tenants=await GetTenantsAsync(user.UserId,ct);
  var tenant=old.TenantId is { } t&&tenants.FirstOrDefault(x=>x.TenantId==t) is { } membership?membership:null;
  var shop=tenant is not null&&old.ShopId is { } sh&&tenant.Shops.Any(x=>x.ShopId==sh)?old.ShopId:(tenant is { Shops.Count: > 0 }?tenant.Shops[0].ShopId:null);
  var issued=await IssueAsync(user,tenant?.TenantId,tenant is null?null:shop,tenants,ct);
  old.ReplacedByTokenId=await db.RefreshTokens.Where(x=>x.TokenHash==SecureTokenService.Hash(issued.Refresh)).Select(x=>x.RefreshTokenId).SingleAsync(ct);
  await db.SaveChangesAsync(ct);
  return issued;
 }

 /// <summary>How long a just-rotated refresh token may still arrive (concurrent refreshes) before it counts as reuse.</summary>
 public static readonly TimeSpan RotationGracePeriod=TimeSpan.FromSeconds(30);

 /// <summary>Revokes every active refresh token of the user, except the one with <paramref name="keepTokenHash"/>.</summary>
 public Task<int> RevokeAllAsync(Guid userId,string? keepTokenHash,CancellationToken ct)=>
  db.RefreshTokens.Where(x=>x.UserId==userId&&x.RevokedAt==null&&(keepTokenHash==null||x.TokenHash!=keepTokenHash))
   .ExecuteUpdateAsync(x=>x.SetProperty(r=>r.RevokedAt,DateTimeOffset.UtcNow),ct);
 public async Task RevokeAsync(string token,CancellationToken ct){var hash=SecureTokenService.Hash(token);var stored=await db.RefreshTokens.SingleOrDefaultAsync(x=>x.TokenHash==hash,ct);if(stored is not null&&stored.RevokedAt is null){stored.RevokedAt=DateTimeOffset.UtcNow;await db.SaveChangesAsync(ct);}}
 private async Task<(AuthResponse Response,string Refresh)> IssueAsync(User user,Guid? tenant,Guid? shop,IReadOnlyList<TenantOption> tenants,CancellationToken ct){var access=jwt.Create(user,tenant,shop);var raw=SecureTokenService.Create();db.RefreshTokens.Add(new RefreshToken{UserId=user.UserId,TenantId=tenant,ShopId=shop,TokenHash=SecureTokenService.Hash(raw),ExpiresAt=DateTimeOffset.UtcNow.AddDays(options.Value.RefreshTokenDays)});await db.SaveChangesAsync(ct);return(new AuthResponse(access.Token,access.ExpiresAt,tenants,tenant,shop),raw);}
 public async Task<IReadOnlyList<TenantOption>> GetTenantsAsync(Guid userId,CancellationToken ct){if(db.Database.CurrentTransaction is not null)return await QueryTenants(userId,ct);await using var tx=await db.Database.BeginTransactionAsync(ct);await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.current_user_id',{userId.ToString()},true)",ct);var result=await QueryTenants(userId,ct);await tx.CommitAsync(ct);return result;}

    // Memberships are visible by user id, but tenants and shops only inside their own tenant context (RLS). Each
    // membership is confirmed first, then its business and shops are read with that tenant set; the caller's tenant
    // setting is restored afterwards because this can run inside a larger transaction.
    private async Task<List<TenantOption>> QueryTenants(Guid userId,CancellationToken ct)
    {
        var tenantIds=await db.TenantUsers.IgnoreQueryFilters().Where(x=>x.UserId==userId&&x.MembershipStatus=="active").OrderBy(x=>x.JoinedAt).Select(x=>x.TenantId).ToListAsync(ct);
        if(tenantIds.Count==0)return [];
        var previous=await db.Database.SqlQueryRaw<string>("SELECT COALESCE(current_setting('app.current_tenant_id', true), '') AS \"Value\"").SingleAsync(ct);
        var result=new List<TenantOption>();
        try
        {
            foreach(var tenantId in tenantIds)
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.current_tenant_id',{tenantId.ToString()},true)",ct);
                var name=await db.Tenants.IgnoreQueryFilters().Where(t=>t.TenantId==tenantId).Select(t=>t.BusinessName).FirstOrDefaultAsync(ct);
                if(name is null)continue;
                var shops=await db.Shops.IgnoreQueryFilters().Where(s=>s.TenantId==tenantId&&s.IsActive).OrderByDescending(s=>s.IsDefault).ThenBy(s=>s.ShopName).Select(s=>new ShopOption(s.ShopId,s.ShopName,s.IsDefault)).ToListAsync(ct);
                result.Add(new TenantOption(tenantId,name,shops));
            }
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.current_tenant_id',{previous},true)",ct);
        }

        return result;
    }
 /// <summary>The signed-in person's language for the app and for their notifications.</summary>
 public async Task<UserPreferencesResponse> GetPreferencesAsync(Guid userId,CancellationToken ct)=>
  new(UserLanguages.Normalize(await db.Users.Where(x=>x.UserId==userId).Select(x=>x.PreferredLanguage).SingleOrDefaultAsync(ct)),UserLanguages.All);
 public async Task<UserPreferencesResponse> UpdatePreferencesAsync(Guid userId,UpdateUserPreferencesRequest request,CancellationToken ct)
 {
  ArgumentNullException.ThrowIfNull(request);
  if(!UserLanguages.All.Contains(request.Language))throw new Vyapar.Application.Common.Exceptions.RequestValidationException(nameof(request.Language),"Choose one of the supported languages.");
  var user=await db.Users.SingleOrDefaultAsync(x=>x.UserId==userId,ct)??throw new Vyapar.Application.Common.Exceptions.ResourceNotFoundException("User not found.");
  user.PreferredLanguage=request.Language;user.UpdatedAt=DateTimeOffset.UtcNow;
  await db.SaveChangesAsync(ct);
  // Registered devices carry the language too (for reference by operators); notifications use the user's setting.
  await db.PushSubscriptions.Where(x=>x.UserId==userId).ExecuteUpdateAsync(x=>x.SetProperty(p=>p.Language,request.Language),ct);
  return new(user.PreferredLanguage,UserLanguages.All);
 }
}
