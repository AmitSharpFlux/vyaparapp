using System.Security.Claims;using Microsoft.AspNetCore.Authorization;using Microsoft.AspNetCore.RateLimiting;using Microsoft.AspNetCore.Mvc;using Vyapar.Api.Modules.Authentication.DTOs;using Vyapar.Api.Modules.Authorization;
namespace Vyapar.Api.Modules.Authentication;
[ApiController,Route("api/v1/auth")]
public sealed class AuthController(AuthenticationService authentication,PasswordRecoveryService recovery,PermissionService permissions):ControllerBase
{
 [HttpPost("register"),AllowAnonymous,EnableRateLimiting("auth")]public async Task<IActionResult> Register(RegisterUserRequest request,CancellationToken ct){var user=await authentication.RegisterAsync(request,ct);return Created("api/v1/auth/me",new{user.UserId,user.Email,user.FullName});}
 [HttpPost("verify-email"),AllowAnonymous,EnableRateLimiting("auth")]public async Task<IActionResult> VerifyEmail(VerifyEmailRequest request,CancellationToken ct){await authentication.VerifyEmailAsync(request.Token,ct);return NoContent();}
 [HttpPost("login"),AllowAnonymous,EnableRateLimiting("login")]public async Task<ActionResult<AuthResponse>> Login(LoginRequest request,CancellationToken ct){var result=await authentication.LoginAsync(request,ct);SetRefresh(result.Refresh);return Ok(result.Response);}
 [HttpPost("refresh"),AllowAnonymous,EnableRateLimiting("auth")]public async Task<ActionResult<AuthResponse>> Refresh(CancellationToken ct){if(!Request.Cookies.TryGetValue("vyapar_refresh",out var token))return Unauthorized();var result=await authentication.RefreshAsync(token,ct);SetRefresh(result.Refresh);return Ok(result.Response);}
 [HttpPost("logout"),Authorize]public async Task<IActionResult> Logout(CancellationToken ct){if(Request.Cookies.TryGetValue("vyapar_refresh",out var token))await authentication.RevokeAsync(token,ct);RefreshTokenCookie.Delete(Response);return NoContent();}
 [HttpPost("select-tenant"),Authorize]public async Task<ActionResult<AuthResponse>> SelectTenant(SelectTenantRequest request,CancellationToken ct){var result=await authentication.SelectTenantAsync(UserId(),request.TenantId,ct);SetRefresh(result.Refresh);return Ok(result.Response);}
 [HttpPost("select-shop"),Authorize]public async Task<ActionResult<AuthResponse>> SelectShop(SelectShopRequest request,CancellationToken ct){var tenant=Guid.Parse(User.FindFirstValue("tenant_id")!);var result=await authentication.SelectShopAsync(UserId(),tenant,request.ShopId,ct);SetRefresh(result.Refresh);return Ok(result.Response);}
 [HttpGet("me"),Authorize]public async Task<IActionResult> Me(CancellationToken ct)=>Ok(new{UserId=UserId(),Email=User.FindFirstValue(ClaimTypes.Email),TenantId=User.FindFirstValue("tenant_id"),ShopId=User.FindFirstValue("shop_id"),Tenants=await authentication.GetTenantsAsync(UserId(),ct),PreferredLanguage=(await authentication.GetPreferencesAsync(UserId(),ct)).Language});
 [HttpGet("me/preferences"),Authorize]public async Task<ActionResult<UserPreferencesResponse>> Preferences(CancellationToken ct)=>Ok(await authentication.GetPreferencesAsync(UserId(),ct));
 [HttpPut("me/preferences"),Authorize]public async Task<ActionResult<UserPreferencesResponse>> UpdatePreferences(UpdateUserPreferencesRequest request,CancellationToken ct)=>Ok(await authentication.UpdatePreferencesAsync(UserId(),request,ct));
 [HttpGet("permissions"),Authorize]public async Task<IActionResult> Permissions(CancellationToken ct)=>Guid.TryParse(User.FindFirstValue("tenant_id"),out var tenant)?Ok(await permissions.GetAsync(UserId(),tenant,ct)):Ok(Array.Empty<string>());
 [HttpPost("forgot-password"),AllowAnonymous,EnableRateLimiting("auth")]public async Task<IActionResult> Forgot(ForgotPasswordRequest request,CancellationToken ct){await recovery.ForgotAsync(request.Email,ct);return Accepted();}
 [HttpPost("reset-password"),AllowAnonymous,EnableRateLimiting("auth")]public async Task<IActionResult> Reset(ResetPasswordRequest request,CancellationToken ct){await recovery.ResetAsync(request.Token,request.NewPassword,ct);return NoContent();}
 [HttpPost("change-password"),Authorize,EnableRateLimiting("auth")]public async Task<IActionResult> Change(ChangePasswordRequest request,CancellationToken ct){Request.Cookies.TryGetValue(RefreshTokenCookie.Name,out var current);await recovery.ChangeAsync(UserId(),request.CurrentPassword,request.NewPassword,current,ct);return NoContent();}
 private Guid UserId()=>Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);private void SetRefresh(string token)=>RefreshTokenCookie.Append(Response,token);
}


