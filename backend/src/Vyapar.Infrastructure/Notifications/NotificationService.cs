using System.Net;
using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Application.Notifications;
using Vyapar.Domain.Entities.Notifications;
using Vyapar.Infrastructure.Configuration;
using Vyapar.Infrastructure.Persistence;

namespace Vyapar.Infrastructure.Notifications;

public sealed class NotificationService(VyaparDbContext db, ITenantContext tenant) : INotificationService
{
    public async Task<NotificationPublishResult> PublishAsync(NotificationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenantId = tenant.CurrentTenantId ?? throw new InvalidOperationException("Notifications need a tenant scope.");
        if (!NotificationCategories.All.Contains(request.Category)) throw new ArgumentException($"Unknown notification category '{request.Category}'.", nameof(request));

        var preference = await db.NotificationPreferences.AsNoTracking()
            .Where(x => x.ShopId == request.ShopId && x.Category == request.Category)
            .Select(x => new { x.InAppEnabled, x.EmailEnabled })
            .FirstOrDefaultAsync(cancellationToken);
        var inApp = preference?.InAppEnabled ?? true;
        var email = preference?.EmailEnabled ?? false;
        if (!inApp && !email) return new NotificationPublishResult(0, 0);

        var recipients = await RecipientsAsync(tenantId, request, cancellationToken);
        var link = request.Link is null ? null : Clip(request.Link, 300);
        int inAppCount = 0, emailCount = 0;
        foreach (var recipient in recipients)
        {
            // Each person reads it in their own language (English when there is no translation).
            var (localTitle, localBody) = NotificationLocalizer.Render(request, recipient.Language);
            var title = Clip(localTitle, 200);
            var body = Clip(localBody, 1000);
            if (inApp)
            {
                inAppCount += await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO notifications (notification_id, tenant_id, shop_id, recipient_user_id, category, title, body, link, source_key, created_at)
                    VALUES ({Guid.CreateVersion7()}, {tenantId}, {request.ShopId}, {recipient.UserId}, {request.Category}, {title}, {body}, {link}, {request.SourceKey}, now())
                    ON CONFLICT (tenant_id, recipient_user_id, source_key) DO NOTHING
                    """, cancellationToken);
            }

            if (email && !string.IsNullOrWhiteSpace(recipient.Email))
                emailCount += await QueueEmailAsync(tenantId, request, recipient.Email!, recipient.UserId, title, body, cancellationToken);
        }

        if (email)
        {
            var (title, body) = (Clip(request.Title, 200), Clip(request.Body, 1000));
            foreach (var external in request.ExternalRecipients ?? [])
            {
                if (!string.IsNullOrWhiteSpace(external.Email))
                    emailCount += await QueueEmailAsync(tenantId, request, external.Email.Trim().ToLowerInvariant(), null, title, body, cancellationToken);
            }
        }

        return new NotificationPublishResult(inAppCount, emailCount);
    }

    private async Task<int> QueueEmailAsync(Guid tenantId, NotificationRequest request, string to, Guid? userId, string subject, string body, CancellationToken cancellationToken)
    {
        var text = request.Link is null ? body : $"{body}\n\nOpen in Vyapar: {request.Link}";
        return await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO email_messages (email_message_id, tenant_id, shop_id, category, recipient_email, recipient_user_id, subject, body, source_key, status, attempts, created_at)
            VALUES ({Guid.CreateVersion7()}, {tenantId}, {request.ShopId}, {request.Category}, {to}, {userId}, {subject}, {text}, {request.SourceKey}, 'pending', 0, now())
            ON CONFLICT (tenant_id, source_key, recipient_email) DO NOTHING
            """, cancellationToken);
    }

    private async Task<List<(Guid UserId, string? Email, string Language)>> RecipientsAsync(Guid tenantId, NotificationRequest request, CancellationToken cancellationToken)
    {
        var members = db.TenantUsers.IgnoreQueryFilters().Where(m => m.TenantId == tenantId && m.MembershipStatus == "active").Select(m => m.UserId);
        var byPermission = request.RecipientPermissions.Count == 0
            ? []
            : await db.UserRoles.IgnoreQueryFilters()
                .Where(r => r.TenantId == tenantId && members.Contains(r.UserId))
                .Join(db.RolePermissions, r => r.RoleId, rp => rp.RoleId, (r, rp) => new { r.UserId, rp.PermissionId })
                .Join(db.Permissions, x => x.PermissionId, p => p.PermissionId, (x, p) => new { x.UserId, p.PermissionCode })
                .Where(x => request.RecipientPermissions.Contains(x.PermissionCode))
                .Select(x => x.UserId).Distinct().ToListAsync(cancellationToken);
        var explicitIds = request.RecipientUserIds ?? [];
        var explicitMembers = explicitIds.Count == 0 ? [] : await members.Where(id => explicitIds.Contains(id)).ToListAsync(cancellationToken);
        var ids = byPermission.Concat(explicitMembers).Where(id => id != request.ExcludeUserId).Distinct().ToList();
        if (ids.Count == 0) return [];
        var users = await db.Users.Where(u => ids.Contains(u.UserId) && u.IsActive).Select(u => new { u.UserId, u.Email, u.PreferredLanguage }).ToListAsync(cancellationToken);
        return users.OrderBy(u => u.UserId).Select(u => (u.UserId, u.Email, u.PreferredLanguage)).ToList();
    }

    private static string Clip(string value, int length) => value.Length <= length ? value : value[..(length - 1)] + "…";
}

public sealed partial class EmailDeliveryService(
    VyaparDbContext db,
    IEmailSender sender,
    IOptions<EmailOptions> options,
    ILogger<EmailDeliveryService> logger) : IEmailDeliveryService
{
    public async Task<int> SendPendingAsync(IReadOnlyCollection<string>? sourceKeys, CancellationToken cancellationToken)
    {
        var maxAttempts = Math.Max(1, options.Value.MaxAttempts);
        var query = db.EmailMessages.Where(x => (x.Status == EmailMessageStatuses.Pending || x.Status == EmailMessageStatuses.Failed) && x.Attempts < maxAttempts);
        if (sourceKeys is { Count: > 0 }) query = query.Where(x => sourceKeys.Contains(x.SourceKey));

        List<EmailMessage> batch;
        await using (var read = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            batch = await query.OrderBy(x => x.CreatedAt).Take(100).AsNoTracking().ToListAsync(cancellationToken);
            await read.CommitAsync(cancellationToken);
        }

        var sent = 0;
        Exception? firstFailure = null;
        foreach (var message in batch)
        {
            string? error = null;
            try
            {
                await sender.SendAsync(new EmailEnvelope(message.RecipientEmail, message.Subject, message.Body), cancellationToken);
                sent++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                error = $"{ex.GetType().Name}: {ex.Message}";
                firstFailure ??= ex;
                SendFailed(logger, ex, message.EmailMessageId, message.Category);
            }

            // Recorded in its own transaction right after the attempt, so a crash never causes a sent e-mail to be resent.
            await using var write = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.EmailMessages.Where(x => x.EmailMessageId == message.EmailMessageId).ExecuteUpdateAsync(x => x
                .SetProperty(m => m.Status, error == null ? EmailMessageStatuses.Sent : EmailMessageStatuses.Failed)
                .SetProperty(m => m.Attempts, m => m.Attempts + 1)
                .SetProperty(m => m.LastError, error == null ? null : error.Length > 2000 ? error[..2000] : error)
                .SetProperty(m => m.SentAt, error == null ? DateTimeOffset.UtcNow : null), cancellationToken);
            await write.CommitAsync(cancellationToken);
        }

        // Surface the failure so the outbox message or scheduled job that queued the e-mail is retried later.
        if (firstFailure is not null) throw new InvalidOperationException("One or more e-mails could not be sent; they will be retried.", firstFailure);
        return sent;
    }

    [LoggerMessage(EventId = 3200, Level = LogLevel.Warning, Message = "E-mail {EmailMessageId} ({Category}) could not be sent")]
    private static partial void SendFailed(ILogger logger, Exception exception, Guid emailMessageId, string category);
}

/// <summary>Development provider: the e-mail is written to the log (recipient and subject only) instead of being sent.</summary>
public sealed partial class LoggingEmailSender(ILogger<LoggingEmailSender> logger) : IEmailSender
{
    public Task SendAsync(EmailEnvelope message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        Logged(logger, message.To, message.Subject);
        return Task.CompletedTask;
    }

    [LoggerMessage(EventId = 3201, Level = LogLevel.Information, Message = "E-mail to {Recipient}: {Subject} (Email:Provider is Log, so nothing was sent)")]
    private static partial void Logged(ILogger logger, string recipient, string subject);
}

/// <summary>Sends through an SMTP server configured in <see cref="EmailOptions.Smtp"/>.</summary>
public sealed class SmtpEmailSender(IOptions<EmailOptions> options) : IEmailSender
{
    public async Task SendAsync(EmailEnvelope message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var settings = options.Value;
        using var client = new SmtpClient(settings.Smtp.Host, settings.Smtp.Port) { EnableSsl = settings.Smtp.UseSsl };
        if (!string.IsNullOrEmpty(settings.Smtp.UserName))
            client.Credentials = new NetworkCredential(settings.Smtp.UserName, settings.Smtp.Password);
        using var mail = new MailMessage(new MailAddress(settings.FromAddress, settings.FromName), new MailAddress(message.To))
        {
            Subject = message.Subject,
            Body = message.Body,
            IsBodyHtml = false,
        };
        await client.SendMailAsync(mail, cancellationToken);
    }
}
