using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vyapar.Application.Common.Models;

namespace Vyapar.Api.Modules.Notifications;

/// <summary>The signed-in person's notifications. Preferences need <c>shop_settings.manage</c>.</summary>
[ApiController, Authorize, Route("api/v1/notifications")]
public sealed class NotificationsController(NotificationsService notifications) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<NotificationResponse>>> List([FromQuery] bool unreadOnly = false, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        Ok(await notifications.ListAsync(unreadOnly, page, pageSize, ct));

    [HttpGet("{notificationId:guid}")]
    public async Task<ActionResult<NotificationResponse>> Get(Guid notificationId, CancellationToken ct) => Ok(await notifications.GetAsync(notificationId, ct));

    [HttpGet("unread-count")]
    public async Task<ActionResult<UnreadCountResponse>> UnreadCount(CancellationToken ct) => Ok(await notifications.UnreadCountAsync(ct));

    [HttpPost("{notificationId:guid}/read")]
    public async Task<ActionResult<NotificationResponse>> MarkRead(Guid notificationId, CancellationToken ct) => Ok(await notifications.MarkReadAsync(notificationId, ct));

    [HttpPost("read-all")]
    public async Task<ActionResult<MarkAllReadResponse>> MarkAllRead(CancellationToken ct) => Ok(await notifications.MarkAllReadAsync(ct));

    [HttpGet("preferences")]
    public async Task<ActionResult<IReadOnlyList<NotificationPreferenceResponse>>> Preferences(CancellationToken ct) => Ok(await notifications.PreferencesAsync(ct));

    [HttpPut("preferences")]
    public async Task<ActionResult<IReadOnlyList<NotificationPreferenceResponse>>> UpdatePreferences(UpdateNotificationPreferencesRequest request, CancellationToken ct) =>
        Ok(await notifications.UpdatePreferencesAsync(request, ct));

    /// <summary>Public push configuration (Firebase web settings and VAPID key), or <c>enabled: false</c>.</summary>
    [HttpGet("push-config")]
    public ActionResult<PushConfigResponse> PushConfig() => Ok(notifications.PushConfig());

    [HttpPost("push-subscriptions")]
    public async Task<ActionResult<PushSubscriptionResponse>> RegisterPush(PushSubscriptionRequest request, CancellationToken ct) =>
        Ok(await notifications.RegisterPushAsync(request, Request.Headers.UserAgent.ToString(), ct));

    [HttpDelete("push-subscriptions")]
    public async Task<ActionResult<PushSubscriptionResponse>> UnregisterPush([FromBody] PushSubscriptionRequest request, CancellationToken ct) =>
        Ok(await notifications.UnregisterPushAsync(request, ct));

    /// <summary>Sends a message to everyone in the shop. Needs <c>shop_settings.manage</c>.</summary>
    [HttpPost("announcements")]
    public async Task<ActionResult<AnnouncementResponse>> Announce(AnnouncementRequest request, CancellationToken ct) =>
        Accepted(await notifications.AnnounceAsync(request, ct));
}
