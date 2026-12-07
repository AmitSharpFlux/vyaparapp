namespace Vyapar.Api.Modules.Authentication;

/// <summary>Writes the HttpOnly refresh-token cookie. Shared by every endpoint that issues a session.</summary>
public static class RefreshTokenCookie
{
    public const string Name = "vyapar_refresh";

    public static void Append(HttpResponse response, string token)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Cookies.Append(Name, token, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = "/api/v1/auth",
            Expires = DateTimeOffset.UtcNow.AddDays(14),
        });
    }
}
