namespace Vyapar.Infrastructure.Configuration;

/// <summary>
/// Browser push notifications. <see cref="Provider"/>: <c>None</c> (off), <c>Log</c> (development: written to the log,
/// nothing is sent) or <c>Fcm</c> (Firebase Cloud Messaging HTTP v1). The worker sends; the API only hands the public
/// web configuration to the browser so it can register.
/// </summary>
public sealed class PushOptions
{
    public const string SectionName = "Push";

    public string Provider { get; set; } = "None";

    /// <summary>Attempts per notification before it is given up (it stays in the in-app list either way).</summary>
    public int MaxAttempts { get; set; } = 3;

    /// <summary>Notifications older than this are no longer pushed (they would arrive too late to be useful).</summary>
    public int MaxAgeMinutes { get; set; } = 240;

    public FcmOptions Fcm { get; set; } = new();

    public bool IsFcm => string.Equals(Provider, "Fcm", StringComparison.OrdinalIgnoreCase);

    public bool IsEnabled => IsFcm || string.Equals(Provider, "Log", StringComparison.OrdinalIgnoreCase);
}

public sealed class FcmOptions
{
    /// <summary>Firebase project id (for the HTTP v1 send endpoint).</summary>
    public string ProjectId { get; set; } = string.Empty;

    /// <summary>
    /// Service-account key used by the worker to send: a path to the JSON key file, or the JSON itself. Secret: supply
    /// it through an environment variable or a secret store, never in a committed settings file.
    /// </summary>
    public string? ServiceAccountFile { get; set; }

    public string? ServiceAccountJson { get; set; }

    /// <summary>Public web-app configuration handed to the browser (these values are not secrets).</summary>
    public FcmWebOptions Web { get; set; } = new();
}

public sealed class FcmWebOptions
{
    public string? ApiKey { get; set; }
    public string? AuthDomain { get; set; }
    public string? ProjectId { get; set; }
    public string? MessagingSenderId { get; set; }
    public string? AppId { get; set; }

    /// <summary>The Web Push certificate's public key (VAPID) from the Firebase console.</summary>
    public string? VapidKey { get; set; }

    public bool IsComplete =>
        !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(ProjectId) && !string.IsNullOrWhiteSpace(MessagingSenderId)
        && !string.IsNullOrWhiteSpace(AppId) && !string.IsNullOrWhiteSpace(VapidKey);
}
