using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Application.Notifications;
using Vyapar.Infrastructure.Configuration;
using Vyapar.Infrastructure.Persistence;

namespace Vyapar.Infrastructure.Notifications;

/// <summary>
/// Pushes new notifications of the current tenant to the recipients' registered browsers, after the transaction that
/// created them has committed. A notification is marked pushed once every device was tried, so re-processing an event
/// never pushes it twice; transient failures are retried up to <see cref="PushOptions.MaxAttempts"/>. Shops can turn
/// push off per category. The push carries only the title, the short text and a link into the app: opening it still
/// needs a signed-in session, and the server checks permissions as usual.
/// </summary>
public sealed partial class PushDeliveryService(
    VyaparDbContext db,
    ITenantContext tenant,
    IPushSender sender,
    IOptions<PushOptions> options,
    TimeProvider clock,
    ILogger<PushDeliveryService> logger) : IPushDeliveryService
{
    public async Task<int> SendPendingAsync(IReadOnlyCollection<string>? sourceKeys, CancellationToken cancellationToken)
    {
        if (!sender.IsEnabled) return 0;
        var tenantId = tenant.CurrentTenantId ?? throw new InvalidOperationException("Push delivery needs a tenant scope.");
        var settings = options.Value;
        var maxAttempts = Math.Max(1, settings.MaxAttempts);
        var since = clock.GetUtcNow().AddMinutes(-Math.Max(1, settings.MaxAgeMinutes));

        List<Pending> batch;
        Dictionary<Guid, List<string>> devices;
        await using (var read = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            var query = db.Notifications.AsNoTracking().Where(n => n.PushedAt == null && n.PushAttempts < maxAttempts && n.CreatedAt >= since);
            if (sourceKeys is { Count: > 0 }) query = query.Where(n => sourceKeys.Contains(n.SourceKey));
            // A shop that turned push off for the category (a missing preference means on).
            query = query.Where(n => !db.NotificationPreferences.Any(p => p.ShopId == n.ShopId && p.Category == n.Category && (!p.PushEnabled || !p.InAppEnabled)));
            batch = await query.OrderBy(n => n.CreatedAt).Take(200)
                .Select(n => new Pending(n.NotificationId, n.RecipientUserId, n.Category, n.Title, n.Body, n.Link, n.PushAttempts))
                .ToListAsync(cancellationToken);
            var users = batch.Select(n => n.RecipientUserId).Distinct().ToList();
            devices = users.Count == 0
                ? []
                : (await db.PushSubscriptions.AsNoTracking().Where(s => s.TenantId == tenantId && users.Contains(s.UserId))
                    .Select(s => new { s.UserId, s.Token }).ToListAsync(cancellationToken))
                    .GroupBy(s => s.UserId).ToDictionary(g => g.Key, g => g.Select(s => s.Token).ToList());
            await read.CommitAsync(cancellationToken);
        }

        var sent = 0;
        var anyFailed = false;
        foreach (var notification in batch)
        {
            var failed = false;
            foreach (var token in devices.GetValueOrDefault(notification.RecipientUserId) ?? [])
            {
                var outcome = await SendOneAsync(new PushMessage(token, notification.NotificationId, notification.Category, notification.Title, notification.Body, notification.Link), cancellationToken);
                if (outcome == PushSendOutcome.Sent) sent++;
                else if (outcome == PushSendOutcome.InvalidToken) await RemoveTokenAsync(token, cancellationToken);
                else failed = true;
            }

            // Recorded right after the attempt, in its own transaction. A notification with no registered device is
            // marked pushed too: devices registered later do not receive old notifications.
            await using var write = await db.Database.BeginTransactionAsync(cancellationToken);
            DateTimeOffset? pushedAt = failed && notification.PushAttempts + 1 < maxAttempts ? null : clock.GetUtcNow();
            await db.Notifications.Where(n => n.NotificationId == notification.NotificationId).ExecuteUpdateAsync(x => x
                .SetProperty(n => n.PushAttempts, n => n.PushAttempts + 1)
                .SetProperty(n => n.PushedAt, pushedAt), cancellationToken);
            await write.CommitAsync(cancellationToken);
            anyFailed |= failed;
        }

        if (anyFailed) throw new InvalidOperationException("One or more push messages could not be sent; they will be retried.");
        return sent;
    }

    private async Task<PushSendOutcome> SendOneAsync(PushMessage message, CancellationToken cancellationToken)
    {
        try
        {
            return await sender.SendAsync(message, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            SendFailed(logger, ex, message.NotificationId);
            return PushSendOutcome.Failed;
        }
    }

    private async Task RemoveTokenAsync(string token, CancellationToken cancellationToken)
    {
        await using var write = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.PushSubscriptions.Where(s => s.Token == token).ExecuteDeleteAsync(cancellationToken);
        await write.CommitAsync(cancellationToken);
    }

    private sealed record Pending(Guid NotificationId, Guid RecipientUserId, string Category, string Title, string Body, string? Link, int PushAttempts);

    [LoggerMessage(EventId = 3300, Level = LogLevel.Warning, Message = "Push for notification {NotificationId} could not be sent")]
    private static partial void SendFailed(ILogger logger, Exception exception, Guid notificationId);
}

/// <summary>Push is switched off (<c>Push:Provider</c> is None): nothing is sent and nothing is marked.</summary>
public sealed class DisabledPushSender : IPushSender
{
    public bool IsEnabled => false;

    public Task<PushSendOutcome> SendAsync(PushMessage message, CancellationToken cancellationToken) => Task.FromResult(PushSendOutcome.Failed);
}

/// <summary>Development provider: the push is written to the log (category and title only) instead of being sent.</summary>
public sealed partial class LoggingPushSender(ILogger<LoggingPushSender> logger) : IPushSender
{
    public bool IsEnabled => true;

    public Task<PushSendOutcome> SendAsync(PushMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        Logged(logger, message.Category, message.Title, message.Link);
        return Task.FromResult(PushSendOutcome.Sent);
    }

    [LoggerMessage(EventId = 3301, Level = LogLevel.Information, Message = "Push ({Category}): {Title} -> {Link} (Push:Provider is Log, so nothing was sent)")]
    private static partial void Logged(ILogger logger, string category, string title, string? link);
}

/// <summary>
/// Firebase Cloud Messaging HTTP v1. Authenticates with a service-account key (a signed JWT exchanged for an OAuth
/// access token, cached until shortly before it expires). The message is a Web Push notification in the format the
/// Angular service worker displays, with a click action that opens the notification's page in the app.
/// </summary>
public sealed class FcmPushSender(IOptions<PushOptions> options, TimeProvider clock) : IPushSender, IDisposable
{
    private const string Scope = "https://www.googleapis.com/auth/firebase.messaging";
    private readonly HttpClient http = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(10) }) { Timeout = TimeSpan.FromSeconds(15) };
    private readonly SemaphoreSlim tokenGate = new(1, 1);
    private ServiceAccount? account;
    private string? accessToken;
    private DateTimeOffset accessTokenExpires;

    public bool IsEnabled => true;

    public async Task<PushSendOutcome> SendAsync(PushMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var settings = options.Value.Fcm;
        var link = message.Link ?? "/notifications";
        var body = new JsonObject
        {
            ["message"] = new JsonObject
            {
                ["token"] = message.Token,
                ["data"] = new JsonObject { ["notificationId"] = message.NotificationId.ToString(), ["category"] = message.Category, ["link"] = link },
                ["webpush"] = new JsonObject
                {
                    ["headers"] = new JsonObject { ["TTL"] = "86400", ["Urgency"] = "normal" },
                    ["notification"] = new JsonObject
                    {
                        ["title"] = message.Title,
                        ["body"] = message.Body,
                        ["icon"] = "/icons/icon-192x192.png",
                        ["badge"] = "/icons/badge-72x72.png",
                        ["tag"] = message.NotificationId.ToString(),
                        ["data"] = new JsonObject
                        {
                            ["notificationId"] = message.NotificationId.ToString(),
                            ["onActionClick"] = new JsonObject
                            {
                                ["default"] = new JsonObject { ["operation"] = "navigateLastFocusedOrOpen", ["url"] = link },
                            },
                        },
                    },
                },
            },
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"https://fcm.googleapis.com/v1/projects/{Uri.EscapeDataString(settings.ProjectId)}/messages:send"))
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", await AccessTokenAsync(cancellationToken));
        using var response = await http.SendAsync(request, cancellationToken);
        if (response.IsSuccessStatusCode) return PushSendOutcome.Sent;
        var error = await response.Content.ReadAsStringAsync(cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound || error.Contains("UNREGISTERED", StringComparison.Ordinal)
            || (response.StatusCode == HttpStatusCode.BadRequest && error.Contains("registration token", StringComparison.OrdinalIgnoreCase)))
            return PushSendOutcome.InvalidToken;
        if (response.StatusCode == HttpStatusCode.Unauthorized) accessToken = null;
        return PushSendOutcome.Failed;
    }

    private async Task<string> AccessTokenAsync(CancellationToken cancellationToken)
    {
        if (accessToken is not null && clock.GetUtcNow() < accessTokenExpires) return accessToken;
        await tokenGate.WaitAsync(cancellationToken);
        try
        {
            if (accessToken is not null && clock.GetUtcNow() < accessTokenExpires) return accessToken;
            account ??= ServiceAccount.Load(options.Value.Fcm);
            var now = clock.GetUtcNow();
            var assertion = account.SignJwt(Scope, now);
            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                ["assertion"] = assertion,
            });
            using var response = await http.PostAsync(new Uri(account.TokenUri), content, cancellationToken);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            accessToken = json.RootElement.GetProperty("access_token").GetString();
            var lifetime = json.RootElement.TryGetProperty("expires_in", out var expires) ? expires.GetInt32() : 3600;
            accessTokenExpires = now.AddSeconds(Math.Max(60, lifetime - 300));
            return accessToken ?? throw new InvalidOperationException("Firebase did not return an access token.");
        }
        finally
        {
            tokenGate.Release();
        }
    }

    public void Dispose()
    {
        http.Dispose();
        tokenGate.Dispose();
        account?.Dispose();
    }

    private sealed class ServiceAccount(string clientEmail, string tokenUri, RSA key) : IDisposable
    {
        public string TokenUri { get; } = tokenUri;

        public static ServiceAccount Load(FcmOptions settings)
        {
            var json = !string.IsNullOrWhiteSpace(settings.ServiceAccountJson) ? settings.ServiceAccountJson
                : !string.IsNullOrWhiteSpace(settings.ServiceAccountFile) ? File.ReadAllText(settings.ServiceAccountFile)
                : throw new InvalidOperationException("Push:Fcm:ServiceAccountFile or Push:Fcm:ServiceAccountJson must be set when Push:Provider is Fcm.");
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var rsa = RSA.Create();
            rsa.ImportFromPem(root.GetProperty("private_key").GetString());
            return new ServiceAccount(
                root.GetProperty("client_email").GetString() ?? throw new InvalidOperationException("The service account has no client_email."),
                root.TryGetProperty("token_uri", out var uri) ? uri.GetString() ?? "https://oauth2.googleapis.com/token" : "https://oauth2.googleapis.com/token",
                rsa);
        }

        public string SignJwt(string scope, DateTimeOffset now)
        {
            var header = Base64Url("""{"alg":"RS256","typ":"JWT"}"""u8.ToArray());
            var claims = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object>
            {
                ["iss"] = clientEmail,
                ["scope"] = scope,
                ["aud"] = TokenUri,
                ["iat"] = now.ToUnixTimeSeconds(),
                ["exp"] = now.AddMinutes(60).ToUnixTimeSeconds(),
            }));
            var unsigned = $"{header}.{claims}";
            var signature = key.SignData(Encoding.ASCII.GetBytes(unsigned), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            return $"{unsigned}.{Base64Url(signature)}";
        }

        public void Dispose() => key.Dispose();

        private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
