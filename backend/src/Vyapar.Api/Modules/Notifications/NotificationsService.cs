using Microsoft.EntityFrameworkCore;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Application.Common.Models;
using Vyapar.Domain.Entities.Notifications;
using Vyapar.Infrastructure.Persistence;

namespace Vyapar.Api.Modules.Notifications;

/// <summary>
/// The signed-in person's in-app notifications for the current business and shop, and the shop's notification
/// preferences. People only ever see notifications addressed to them; row-level security keeps businesses apart.
/// </summary>
public sealed class NotificationsService(
    VyaparDbContext db,
    ITenantContext tenant,
    PermissionGuard guard,
    TimeProvider clock,
    Microsoft.Extensions.Options.IOptions<Vyapar.Infrastructure.Configuration.PushOptions> pushOptions)
{
    public const int MaxPageSize = 100;

    private static readonly Dictionary<string, (string Label, string Description)> Categories = new(StringComparer.Ordinal)
    {
        [NotificationCategories.OrderStatus] = ("Order status", "Orders waiting for confirmation, and status changes of orders you created."),
        [NotificationCategories.BulkFulfillment] = ("Bulk order fulfillment", "Fulfillment batches of bulk orders being packed, dispatched or delivered."),
        [NotificationCategories.ReturnDecision] = ("Sales return approvals", "Returns waiting for approval, and decisions on returns you raised."),
        [NotificationCategories.PaymentReceived] = ("Payments received", "Each customer payment recorded in the shop (not shown to the person who recorded it)."),
        [NotificationCategories.PaymentReminder] = ("Payment reminders", "Daily reminders of invoices due soon or overdue. With e-mail on, customers with an e-mail address are reminded too."),
        [NotificationCategories.OverdueInvoices] = ("Overdue invoices", "A daily summary of invoices past their due date."),
        [NotificationCategories.LowStock] = ("Low stock", "Stock falling to or below its minimum, and a daily low-stock summary."),
        [NotificationCategories.DailySalesSummary] = ("Daily sales summary", "End-of-day totals: invoiced, collected and new orders."),
        [NotificationCategories.ReportReady] = ("Report exports", "Your large report exports are ready to download (or failed)."),
        [NotificationCategories.Announcement] = ("Shop announcements", "Messages from the shop's managers to everyone in the shop."),
    };

    public async Task<PagedResult<NotificationResponse>> ListAsync(bool unreadOnly, int page, int pageSize, CancellationToken ct)
    {
        var query = Mine();
        if (unreadOnly) query = query.Where(x => x.ReadAt == null);
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.NotificationId)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new NotificationResponse(x.NotificationId, x.Category, x.Title, x.Body, x.Link, x.CreatedAt, x.ReadAt))
            .ToListAsync(ct);
        return new PagedResult<NotificationResponse>(items, page, pageSize, total);
    }

    public async Task<NotificationResponse> GetAsync(Guid notificationId, CancellationToken ct) =>
        await Mine().Where(x => x.NotificationId == notificationId)
            .Select(x => new NotificationResponse(x.NotificationId, x.Category, x.Title, x.Body, x.Link, x.CreatedAt, x.ReadAt))
            .FirstOrDefaultAsync(ct)
        ?? throw new ResourceNotFoundException("Notification not found.");

    public async Task<UnreadCountResponse> UnreadCountAsync(CancellationToken ct) =>
        new(await Mine().CountAsync(x => x.ReadAt == null, ct));

    public async Task<NotificationResponse> MarkReadAsync(Guid notificationId, CancellationToken ct)
    {
        var notification = await Mine().AsTracking().FirstOrDefaultAsync(x => x.NotificationId == notificationId, ct)
            ?? throw new ResourceNotFoundException("Notification not found.");
        notification.ReadAt ??= clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return new NotificationResponse(notification.NotificationId, notification.Category, notification.Title, notification.Body, notification.Link, notification.CreatedAt, notification.ReadAt);
    }

    public async Task<MarkAllReadResponse> MarkAllReadAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return new MarkAllReadResponse(await Mine().Where(x => x.ReadAt == null).ExecuteUpdateAsync(x => x.SetProperty(n => n.ReadAt, now), ct));
    }

    public async Task<IReadOnlyList<NotificationPreferenceResponse>> PreferencesAsync(CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.ShopSettingsManage, ct);
        var shopId = ShopId();
        var stored = await db.NotificationPreferences.AsNoTracking().Where(x => x.ShopId == shopId).ToDictionaryAsync(x => x.Category, StringComparer.Ordinal, ct);
        return Categories.Select(c => stored.TryGetValue(c.Key, out var p)
                ? new NotificationPreferenceResponse(c.Key, c.Value.Label, c.Value.Description, p.InAppEnabled, p.EmailEnabled, p.PushEnabled, false)
                : new NotificationPreferenceResponse(c.Key, c.Value.Label, c.Value.Description, true, false, true, true))
            .ToList();
    }

    public async Task<IReadOnlyList<NotificationPreferenceResponse>> UpdatePreferencesAsync(UpdateNotificationPreferencesRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ShopSettingsManage, ct);
        if (request.Items is null || request.Items.Count == 0) throw new RequestValidationException(nameof(request.Items), "Give at least one preference.");
        var unknown = request.Items.FirstOrDefault(x => !Categories.ContainsKey(x.Category ?? string.Empty));
        if (unknown is not null) throw new RequestValidationException(nameof(request.Items), $"Unknown notification category '{unknown.Category}'.");
        if (request.Items.GroupBy(x => x.Category).Any(g => g.Count() > 1)) throw new RequestValidationException(nameof(request.Items), "Each category may appear once.");

        var (tenantId, userId, shopId) = (TenantId(), UserId(), ShopId());
        var stored = await db.NotificationPreferences.Where(x => x.ShopId == shopId).ToDictionaryAsync(x => x.Category, StringComparer.Ordinal, ct);
        var now = clock.GetUtcNow();
        foreach (var item in request.Items)
        {
            if (!stored.TryGetValue(item.Category, out var preference))
            {
                preference = new NotificationPreference { TenantId = tenantId, ShopId = shopId, Category = item.Category };
                db.NotificationPreferences.Add(preference);
            }

            preference.InAppEnabled = item.InAppEnabled;
            preference.EmailEnabled = item.EmailEnabled;
            if (item.PushEnabled is bool push) preference.PushEnabled = push;
            preference.UpdatedByUserId = userId;
            preference.UpdatedAt = now;
        }

        await db.SaveChangesAsync(ct);
        return await PreferencesAsync(ct);
    }

    /// <summary>The public push configuration for this deployment (null Firebase settings when push is off).</summary>
    public PushConfigResponse PushConfig()
    {
        var options = pushOptions.Value;
        var web = options.Fcm.Web;
        if (options.IsFcm && web.IsComplete)
            return new PushConfigResponse(true, "Fcm", new FirebaseWebConfig(web.ApiKey!, web.AuthDomain, web.ProjectId!, web.MessagingSenderId!, web.AppId!), web.VapidKey);
        return new PushConfigResponse(false, options.Provider, null, null);
    }

    /// <summary>
    /// Registers this browser for the signed-in person in the current business. A token already registered (for
    /// example by someone who used the device before) moves to the caller, so one device never receives two people's
    /// notifications.
    /// </summary>
    public async Task<PushSubscriptionResponse> RegisterPushAsync(PushSubscriptionRequest request, string? userAgent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (tenantId, userId) = (TenantId(), UserId());
        var token = request.Token.Trim();
        var agent = string.IsNullOrWhiteSpace(userAgent) ? null : userAgent.Length > 300 ? userAgent[..300] : userAgent;
        var language = await db.Users.Where(u => u.UserId == userId).Select(u => u.PreferredLanguage).FirstOrDefaultAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO push_subscriptions (token, user_id, tenant_id, user_agent, language, created_at, last_seen_at)
            VALUES ({token}, {userId}, {tenantId}, {agent}, {language}, now(), now())
            ON CONFLICT (token) DO UPDATE SET user_id = EXCLUDED.user_id, tenant_id = EXCLUDED.tenant_id,
                user_agent = EXCLUDED.user_agent, language = EXCLUDED.language, last_seen_at = now()
            """, ct);
        // Keep the number of devices per person bounded: the least recently seen ones go first.
        var stale = await db.PushSubscriptions.Where(x => x.UserId == userId && x.TenantId == tenantId)
            .OrderByDescending(x => x.LastSeenAt).Skip(MaxDevicesPerUser).Select(x => x.Token).ToListAsync(ct);
        if (stale.Count > 0) await db.PushSubscriptions.Where(x => stale.Contains(x.Token)).ExecuteDeleteAsync(ct);
        return new PushSubscriptionResponse(true, await db.PushSubscriptions.CountAsync(x => x.UserId == userId && x.TenantId == tenantId, ct));
    }

    /// <summary>Removes this browser's registration (on sign-out, or when push is turned off). Only the caller's own token is removed.</summary>
    public async Task<PushSubscriptionResponse> UnregisterPushAsync(PushSubscriptionRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var userId = UserId();
        var token = request.Token.Trim();
        await db.PushSubscriptions.Where(x => x.Token == token && x.UserId == userId).ExecuteDeleteAsync(ct);
        return new PushSubscriptionResponse(false, await db.PushSubscriptions.CountAsync(x => x.UserId == userId, ct));
    }

    /// <summary>
    /// Queues a shop announcement. It goes through the outbox like every other notification: the worker writes it to
    /// each member's notification list and pushes it, so the request returns at once and nothing is sent twice.
    /// </summary>
    public async Task<AnnouncementResponse> AnnounceAsync(AnnouncementRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ShopSettingsManage, ct);
        var (tenantId, userId, shopId) = (TenantId(), UserId(), ShopId());
        var id = Guid.CreateVersion7();
        var now = clock.GetUtcNow();
        db.OutboxMessages.Add(new Vyapar.Domain.Entities.Inventory.OutboxMessage
        {
            TenantId = tenantId,
            ShopId = shopId,
            EventType = Vyapar.Domain.Entities.Inventory.OutboxEventTypes.Announcement,
            IdempotencyKey = $"announcement:{id:N}",
            Payload = System.Text.Json.JsonSerializer.Serialize(
                new Vyapar.Infrastructure.Outbox.OutboxPayloads.Announcement(id, request.Title.Trim(), request.Message.Trim(), string.IsNullOrWhiteSpace(request.Link) ? null : request.Link.Trim(), userId),
                Vyapar.Infrastructure.Outbox.OutboxPayloads.Json),
            OccurredAt = now,
        });
        await db.SaveChangesAsync(ct);
        return new AnnouncementResponse(id, now);
    }

    public const int MaxDevicesPerUser = 10;

    private IQueryable<Notification> Mine()
    {
        var (userId, shopId) = (UserId(), ShopId());
        return db.Notifications.AsNoTracking().Where(x => x.RecipientUserId == userId && x.ShopId == shopId);
    }

    private Guid TenantId() => tenant.CurrentTenantId ?? throw new PermissionDeniedException("Select a business before performing this action.");

    private Guid UserId() => tenant.CurrentUserId ?? throw new PermissionDeniedException("Sign in to see notifications.");

    private Guid ShopId() => tenant.CurrentShopId ?? throw new PermissionDeniedException("Select a business before performing this action.");
}
