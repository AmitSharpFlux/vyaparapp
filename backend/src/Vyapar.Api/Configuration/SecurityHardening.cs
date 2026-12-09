using System.Globalization;
using System.Net;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;

namespace Vyapar.Api.Configuration;

/// <summary>Rate limits, reverse-proxy and response-header settings (section <c>Security</c>).</summary>
public sealed class SecurityOptions
{
    public const string SectionName = "Security";

    /// <summary>Sign-in attempts per client IP per minute.</summary>
    public int LoginPerMinute { get; set; } = 10;

    /// <summary>Other anonymous or sensitive account requests (register, refresh, password reset, verify, change password) per IP per minute.</summary>
    public int AuthPerMinute { get; set; } = 30;

    /// <summary>All other API requests per signed-in user (or per IP when anonymous) per minute. 0 turns the limit off.</summary>
    public int ApiPerMinute { get; set; } = 1200;

    /// <summary>Trust <c>X-Forwarded-For</c>/<c>X-Forwarded-Proto</c> from the reverse proxy.</summary>
    public bool BehindReverseProxy { get; set; }

    /// <summary>Proxy addresses or CIDR networks whose forwarded headers are trusted (e.g. <c>172.16.0.0/12</c>). Empty trusts only loopback.</summary>
    public string[] TrustedProxies { get; set; } = [];

    /// <summary>Send HSTS (only over HTTPS, only outside Development).</summary>
    public bool UseHsts { get; set; } = true;
}

public static class SecurityHardening
{
    public const string LoginPolicy = "login";
    public const string AuthPolicy = "auth";

    public static IServiceCollection AddVyaparSecurity(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(SecurityOptions.SectionName).Get<SecurityOptions>() ?? new SecurityOptions();
        services.AddOptions<SecurityOptions>().Bind(configuration.GetSection(SecurityOptions.SectionName))
            .Validate(x => x.LoginPerMinute > 0 && x.AuthPerMinute > 0 && x.ApiPerMinute >= 0, "Security rate limits must be positive.")
            .ValidateOnStart();

        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.OnRejected = (context, _) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                    context.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                return ValueTask.CompletedTask;
            };
            limiter.AddPolicy(LoginPolicy, context => Window("login:" + ClientIp(context), Settings(context).LoginPerMinute));
            limiter.AddPolicy(AuthPolicy, context => Window("auth:" + ClientIp(context), Settings(context).AuthPerMinute));
            limiter.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            {
                var perMinute = Settings(context).ApiPerMinute;
                // Health probes are never limited.
                if (perMinute == 0 || context.Request.Path.StartsWithSegments("/health")) return RateLimitPartition.GetNoLimiter("none");
                var user = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
                return Window(user is null ? "api-ip:" + ClientIp(context) : "api-user:" + user, perMinute);
            });
        });

        services.Configure<ForwardedHeadersOptions>(forwarded =>
        {
            forwarded.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
            forwarded.ForwardLimit = 2;
            foreach (var entry in options.TrustedProxies)
            {
                if (entry.Contains('/', StringComparison.Ordinal))
                    forwarded.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(entry));
                else
                    forwarded.KnownProxies.Add(IPAddress.Parse(entry));
            }
        });
        services.AddHsts(hsts =>
        {
            hsts.MaxAge = TimeSpan.FromDays(365);
            hsts.IncludeSubDomains = true;
        });
        return services;
    }

    /// <summary>Forwarded headers, HSTS and security headers. Call first in the pipeline.</summary>
    public static IApplicationBuilder UseVyaparSecurityHeaders(this WebApplication app)
    {
        var options = app.Configuration.GetSection(SecurityOptions.SectionName).Get<SecurityOptions>() ?? new SecurityOptions();
        if (options.BehindReverseProxy) app.UseForwardedHeaders();
        if (options.UseHsts && !app.Environment.IsDevelopment()) app.UseHsts();
        app.Use(async (context, next) =>
        {
            var headers = context.Response.Headers;
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            headers["Cross-Origin-Opener-Policy"] = "same-origin";
            // The API only returns JSON and files, never pages: nothing in a response may run or be framed.
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
                headers.CacheControl = "no-store";
            }
            await next();
        });
        return app;
    }

    /// <summary>
    /// Refuses to start outside Development with settings that are only safe on a developer machine: a missing or
    /// sample signing key, a sample database password, open CORS, or wildcard hosts.
    /// </summary>
    public static IReadOnlyList<string> ProductionConfigurationProblems(IConfiguration configuration)
    {
        var problems = new List<string>();
        var key = configuration["Jwt:SigningKey"] ?? string.Empty;
        if (key.Length < 32 || key.Contains("development", StringComparison.OrdinalIgnoreCase) || key.Contains("change", StringComparison.OrdinalIgnoreCase) || key.Contains("replace", StringComparison.OrdinalIgnoreCase))
            problems.Add("Jwt:SigningKey must be a random secret of at least 32 characters.");
        var database = configuration.GetConnectionString("VyaparDatabase") ?? string.Empty;
        if (database.Length == 0)
            problems.Add("ConnectionStrings:VyaparDatabase is required.");
        else if (database.Contains("local_only", StringComparison.OrdinalIgnoreCase) || database.Contains("replace_", StringComparison.OrdinalIgnoreCase))
            problems.Add("ConnectionStrings:VyaparDatabase uses a sample password.");
        var origins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        if (origins.Any(o => o == "*" || !o.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            problems.Add("Cors:AllowedOrigins must list explicit https:// origins.");
        if ((configuration["AllowedHosts"] ?? "*") == "*")
            problems.Add("AllowedHosts must list the public host name(s) (e.g. app.example.com;localhost).");
        if (string.Equals(configuration["Email:Provider"], "Smtp", StringComparison.OrdinalIgnoreCase)
            && !(configuration["App:PublicUrl"] ?? string.Empty).StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            problems.Add("App:PublicUrl must be the https:// address of the web app (used in password-reset links).");
        return problems;
    }

    private static RateLimitPartition<string> Window(string key, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permits, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true,
        });

    private static SecurityOptions Settings(HttpContext context) =>
        context.RequestServices.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<SecurityOptions>>().CurrentValue;

    private static string ClientIp(HttpContext context) => context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}
