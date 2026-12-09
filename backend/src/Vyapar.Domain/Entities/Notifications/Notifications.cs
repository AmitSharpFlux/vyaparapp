using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Notifications;

/// <summary>What a notification is about; each shop chooses per category whether it is shown in-app and/or e-mailed.</summary>
public static class NotificationCategories
{
    public const string OrderStatus = "order_status";
    public const string BulkFulfillment = "bulk_fulfillment";
    public const string ReturnDecision = "return_decision";
    public const string PaymentReminder = "payment_reminder";
    public const string OverdueInvoices = "overdue_invoices";
    public const string LowStock = "low_stock";
    public const string DailySalesSummary = "daily_sales_summary";
    public const string ReportReady = "report_ready";
    public const string PaymentReceived = "payment_received";
    public const string Announcement = "announcement";

    public static readonly IReadOnlyList<string> All =
        [OrderStatus, BulkFulfillment, ReturnDecision, PaymentReceived, PaymentReminder, OverdueInvoices, LowStock, DailySalesSummary, ReportReady, Announcement];
}

/// <summary>
/// An in-app message for one user in one shop. <see cref="SourceKey"/> names the event that produced it (for example
/// <c>order-status:{historyId}</c>), and is unique per recipient, so re-processing an event never shows it twice.
/// </summary>
public sealed class Notification : ITenantOwnedEntity
{
    public Guid NotificationId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid RecipientUserId { get; set; }
    public required string Category { get; set; }
    public required string Title { get; set; }
    public required string Body { get; set; }
    public string? Link { get; set; }
    public required string SourceKey { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReadAt { get; set; }

    /// <summary>When browser push was attempted for it (null: not yet, or push is off for its category).</summary>
    public DateTimeOffset? PushedAt { get; set; }
    public int PushAttempts { get; set; }
}

/// <summary>A shop's choice for one category. A missing row means the default: in-app on, e-mail off.</summary>
public sealed class NotificationPreference : ITenantOwnedEntity
{
    public Guid NotificationPreferenceId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public required string Category { get; set; }
    public bool InAppEnabled { get; set; } = true;
    public bool EmailEnabled { get; set; }

    /// <summary>Browser push to the recipients' registered devices (only when in-app is on).</summary>
    public bool PushEnabled { get; set; } = true;
    public Guid? UpdatedByUserId { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public static class EmailMessageStatuses
{
    public const string Pending = "pending";
    public const string Sent = "sent";
    public const string Failed = "failed";
}

/// <summary>
/// One e-mail to one address, kept as a delivery log. Unique per (source, recipient), so a retried event sends each
/// e-mail at most once: an e-mail already marked sent is never sent again.
/// </summary>
public sealed class EmailMessage : ITenantOwnedEntity
{
    public Guid EmailMessageId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid? ShopId { get; set; }
    public required string Category { get; set; }
    public required string RecipientEmail { get; set; }
    public Guid? RecipientUserId { get; set; }
    public required string Subject { get; set; }
    public required string Body { get; set; }
    public required string SourceKey { get; set; }
    public string Status { get; set; } = EmailMessageStatuses.Pending;
    public int Attempts { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? SentAt { get; set; }
}

/// <summary>
/// A browser registered for push (a Firebase Cloud Messaging token). The token identifies the browser, so it belongs
/// to whoever signed in last on it: registering again moves it to the new user and business, and signing out deletes
/// it, so a shared device never receives the previous user's notifications.
/// </summary>
public sealed class PushSubscription
{
    public required string Token { get; set; }
    public Guid UserId { get; set; }
    public Guid TenantId { get; set; }
    public string? UserAgent { get; set; }
    public string? Language { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LastSeenAt { get; set; } = DateTimeOffset.UtcNow;
}
