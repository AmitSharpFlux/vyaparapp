using System.Security.Claims;using Vyapar.Application.Common.Interfaces;
namespace Vyapar.Api.Middleware;
public sealed class CurrentUserService(IHttpContextAccessor accessor):ICurrentUserService
{public Guid? CurrentUserId=>Guid.TryParse(accessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier),out var id)?id:null;public bool IsAuthenticated=>accessor.HttpContext?.User.Identity?.IsAuthenticated==true;}
