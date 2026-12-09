namespace Vyapar.Application.Notifications;

/// <summary>An e-mail address outside the staff list, such as a customer receiving a payment reminder.</summary>
public sealed record ExternalRecipient(string Email, string? Name);

/// <summary>
/// One notification to publish in the current tenant. Staff recipients are the active members holding any of
/// <see cref="RecipientPermissions"/> plus <see cref="RecipientUserIds"/>, minus <see cref="ExcludeUserId"/> (usually
/// the person who caused it). <see cref="SourceKey"/> identifies the event; publishing the same key again is a no-op.
/// </summary>
public sealed record NotificationRequest(
    Guid ShopId,
    string Category,
    string Title,
    string Body,
    string? Link,
    string SourceKey,
    IReadOnlyList<string> RecipientPermissions,
    IReadOnlyList<Guid>? RecipientUserIds = null,
    Guid? ExcludeUserId = null,
    IReadOnlyList<ExternalRecipient>? ExternalRecipients = null,
    NotificationTemplate? Template = null);

/// <summary>
/// Lets each staff recipient read the notification in their own language. <see cref="NotificationRequest.Title"/> and
/// <see cref="NotificationRequest.Body"/> are the English text; for other languages the template <see cref="Key"/> is
/// rendered with <see cref="Args"/>. An argument starting with <c>@</c> is a status code shown by its translated label.
/// External recipients (customers) receive the English text.
/// </summary>
public sealed record NotificationTemplate(string Key, IReadOnlyDictionary<string, string> Args);

public sealed record NotificationPublishResult(int InApp, int Emails);

/// <summary>
/// Writes in-app notifications and queues e-mails according to the shop's preferences. Must run inside a tenant
/// scope and a transaction; e-mails are only queued here and sent after commit by <see cref="IEmailDeliveryService"/>.
/// </summary>
public interface INotificationService
{
    Task<NotificationPublishResult> PublishAsync(NotificationRequest request, CancellationToken cancellationToken);
}

/// <summary>Sends queued e-mails of the current tenant. Sent e-mails are never sent again.</summary>
public interface IEmailDeliveryService
{
    /// <summary>Sends pending (and retryable failed) e-mails, optionally only those of the given sources. Returns how many were sent.</summary>
    Task<int> SendPendingAsync(IReadOnlyCollection<string>? sourceKeys, CancellationToken cancellationToken);
}

public sealed record EmailEnvelope(string To, string Subject, string Body);

/// <summary>The e-mail provider (SMTP, or the log in development).</summary>
public interface IEmailSender
{
    Task SendAsync(EmailEnvelope message, CancellationToken cancellationToken);
}

/// <summary>One browser push message to one registered device.</summary>
public sealed record PushMessage(string Token, Guid NotificationId, string Category, string Title, string Body, string? Link);

public enum PushSendOutcome
{
    Sent,
    /// <summary>The token is no longer valid (browser unsubscribed or app removed): the registration is deleted.</summary>
    InvalidToken,
    /// <summary>A transient failure: retried later.</summary>
    Failed,
}

/// <summary>The push provider (Firebase Cloud Messaging, or the log in development).</summary>
public interface IPushSender
{
    bool IsEnabled { get; }
    Task<PushSendOutcome> SendAsync(PushMessage message, CancellationToken cancellationToken);
}

/// <summary>Pushes the current tenant's new notifications to their recipients' registered browsers. Each notification is pushed at most once.</summary>
public interface IPushDeliveryService
{
    Task<int> SendPendingAsync(IReadOnlyCollection<string>? sourceKeys, CancellationToken cancellationToken);
}
