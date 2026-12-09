using Microsoft.Extensions.Options;
using Vyapar.Application.Notifications;

namespace Vyapar.Api.Modules.Authentication;

/// <summary>Public address of the web app, used in links sent by e-mail (section <c>App</c>).</summary>
public sealed class AppOptions
{
    public const string SectionName = "App";

    /// <summary>e.g. <c>https://app.example.com</c>. Required outside Development when e-mail is sent through SMTP.</summary>
    public string PublicUrl { get; set; } = "http://localhost:4200";
}

/// <summary>
/// Sends account e-mails (e-mail verification, password reset) through the configured e-mail provider
/// (<c>Email:Provider</c> = <c>Smtp</c> in production; <c>Log</c> writes only recipient and subject, never the token).
/// </summary>
public sealed class AccountEmailService(IEmailSender sender, IOptions<AppOptions> app) : IDevelopmentEmailService
{
    public Task SendPasswordResetAsync(string email, string token, CancellationToken ct) =>
        sender.SendAsync(new EmailEnvelope(email, "Reset your Vyapar password",
            $"""
            We received a request to reset the password for this e-mail address.

            Choose a new password here (the link works for 30 minutes and only once):
            {Link("/auth/reset-password", token)}

            If you did not ask for this, ignore this e-mail; your password stays the same.
            """), ct);

    public Task SendEmailVerificationAsync(string email, string token, CancellationToken ct) =>
        sender.SendAsync(new EmailEnvelope(email, "Confirm your e-mail address for Vyapar",
            $"""
            Welcome to Vyapar.

            Confirm your e-mail address here (the link works for 24 hours):
            {Link("/auth/verify-email", token)}
            """), ct);

    private string Link(string path, string token) => $"{app.Value.PublicUrl.TrimEnd('/')}{path}?token={Uri.EscapeDataString(token)}";
}
