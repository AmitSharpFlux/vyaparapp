namespace Vyapar.Api.Modules.Notifications;

public sealed record NotificationResponse(
    Guid NotificationId,
    string Category,
    string Title,
    string Body,
    string? Link,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReadAt);

public sealed record UnreadCountResponse(int UnreadCount);

public sealed record MarkAllReadResponse(int Updated);

/// <param name="InAppEnabled">Show in the notification bell of the staff who receive it.</param>
/// <param name="EmailEnabled">Also e-mail it (staff with an e-mail address; customers for payment reminders).</param>
/// <param name="PushEnabled">Also push it to the recipients' registered browsers and phones.</param>
public sealed record NotificationPreferenceResponse(string Category, string Label, string Description, bool InAppEnabled, bool EmailEnabled, bool PushEnabled, bool IsDefault);

/// <param name="PushEnabled">Omitted: unchanged (on for a new preference).</param>
public sealed record NotificationPreferenceItem(string Category, bool InAppEnabled, bool EmailEnabled, bool? PushEnabled = null);

public sealed record UpdateNotificationPreferencesRequest(IReadOnlyList<NotificationPreferenceItem> Items);

/// <summary>
/// What the browser needs to register for push. <see cref="Firebase"/> holds Firebase's public web configuration (not
/// secret); it is null when push is off or not configured, and the app then hides the push option.
/// </summary>
public sealed record PushConfigResponse(bool Enabled, string Provider, FirebaseWebConfig? Firebase, string? VapidKey);

public sealed record FirebaseWebConfig(string ApiKey, string? AuthDomain, string ProjectId, string MessagingSenderId, string AppId);

public sealed class PushSubscriptionRequest
{
    /// <summary>The Firebase registration token of this browser.</summary>
    [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(500, MinimumLength = 20),
     System.ComponentModel.DataAnnotations.RegularExpression("^[A-Za-z0-9_:-]+$", ErrorMessage = "The push token is not valid.")]
    public string Token { get; init; } = string.Empty;
}

public sealed record PushSubscriptionResponse(bool Registered, int Devices);

public sealed class AnnouncementRequest
{
    [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(120, MinimumLength = 3)]
    public string Title { get; init; } = string.Empty;

    [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(800, MinimumLength = 3)]
    public string Message { get; init; } = string.Empty;

    /// <summary>Optional page in the app to open, such as <c>/products</c>. Only app-relative links are accepted.</summary>
    [System.ComponentModel.DataAnnotations.StringLength(300), System.ComponentModel.DataAnnotations.RegularExpression("^/(?!/)[A-Za-z0-9/_?=&.-]*$", ErrorMessage = "Use a page of this app, such as /products.")]
    public string? Link { get; init; }
}

public sealed record AnnouncementResponse(Guid AnnouncementId, DateTimeOffset QueuedAt);
