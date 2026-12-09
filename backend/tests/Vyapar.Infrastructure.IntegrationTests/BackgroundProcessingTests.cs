#pragma warning disable CA1861 // inline request payloads in tests
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Vyapar.Application.Caching;
using Vyapar.Application.Inventory;
using Vyapar.Domain.Entities.Inventory;
using Vyapar.Infrastructure.Background;
using Vyapar.Infrastructure.Caching;
using Vyapar.Infrastructure.Configuration;
using Vyapar.Infrastructure.Outbox;
using Vyapar.Infrastructure.Persistence;
using Vyapar.Infrastructure.Persistence.Repositories.Inventory;
using static Vyapar.Infrastructure.IntegrationTests.ApiJson;

namespace Vyapar.Infrastructure.IntegrationTests;

/// <summary>
/// Prompt 18: tenant caching and invalidation, Redis fallback, the transactional outbox (creation, processing, retries,
/// dead letters, leases, duplicate prevention), notifications and their preferences, scheduled jobs and monitoring.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class BackgroundProcessingTests(ApiTestFixture fixture)
{
    private const string EmptyJson = "{}";
    private static readonly Guid Kg = Guid.Parse("00000000-0000-0000-0000-000000003001");
    private static readonly Guid Packet = Guid.Parse("00000000-0000-0000-0000-000000003008");
    private static readonly Guid RetailType = Guid.Parse("00000000-0000-0000-0000-000000002001");

    // ---------------------------------------------------------------- caching

    [Fact]
    public async Task CategoryTreeIsCachedPerTenantAndInvalidatedByChanges()
    {
        var a = await fixture.OnboardAsync("cache-a");
        var b = await fixture.OnboardAsync("cache-b");
        using var clientA = fixture.Client(a.Token);
        using var clientB = fixture.Client(b.Token);
        var grains = Id(await ReadAsync(await clientA.PostAsJsonAsync("/api/v1/product-categories", new { categoryName = "Grains" }), HttpStatusCode.Created), "productCategoryId");

        Assert.Equal("Grains", Names(await GetArrayAsync(clientA, "/api/v1/product-categories/tree")).Single());

        // A change made behind the application's back is not seen: the tree is served from the cache.
        await ApiTestFixture.ExecuteAsync($"UPDATE product_categories SET category_name = 'Renamed outside' WHERE product_category_id = '{grains}'");
        Assert.Equal("Grains", Names(await GetArrayAsync(clientA, "/api/v1/product-categories/tree")).Single());

        // The same request in another business never sees the first business's cached tree.
        Assert.Empty(await GetArrayAsync(clientB, "/api/v1/product-categories/tree"));

        // A change through the application invalidates the catalogue cache of that business only.
        await ReadAsync(await clientA.PostAsJsonAsync("/api/v1/product-categories", new { categoryName = "Pulses" }), HttpStatusCode.Created);
        var names = Names(await GetArrayAsync(clientA, "/api/v1/product-categories/tree"));
        Assert.Contains("Renamed outside", names);
        Assert.Contains("Pulses", names);
        Assert.Empty(await GetArrayAsync(clientB, "/api/v1/product-categories/tree"));
    }

    [Fact]
    public async Task PriceResolutionIsCachedAndInvalidatedWhenPricesChange()
    {
        var s = await SetupAsync("cache-price");
        using var client = fixture.Client(s.Owner.Token);
        async Task<decimal> PriceAsync() => (await ReadAsync(await client.PostAsJsonAsync("/api/v1/pricing/resolve", new { productSkuId = s.SkuId }), HttpStatusCode.OK))
            [0]!["sellingPrice"]!.GetValue<decimal>();

        Assert.Equal(100m, await PriceAsync());
        Assert.Equal(100m, await PriceAsync());
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/price-lists/{s.PriceListId}/items", new { productSkuId = s.SkuId, sellingPrice = 120m, reason = "Revision" }), HttpStatusCode.OK);
        Assert.Equal(120m, await PriceAsync());
    }

    [Fact]
    public async Task CacheFallsBackToTheDatabaseWhenRedisFails()
    {
        var options = Options.Create(new CachingOptions { RedisRetryAfterSeconds = 60 });
        var availability = new CacheAvailability(options, TimeProvider.System);
        var cache = new RedisCacheService(new FailingDistributedCache(), availability, NullLogger<RedisCacheService>.Instance);

        // Reads miss and writes are dropped instead of failing the request; the breaker then skips Redis entirely.
        Assert.Null(await cache.GetAsync<string>("any"));
        await cache.SetAsync("any", "value", TimeSpan.FromMinutes(1));
        Assert.False(availability.IsAvailable);

        var context = new TenantContext();
        context.Initialize(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var tenantCache = new TenantCache(cache, new TenantCacheVersions(cache, options), availability, context, options);
        var calls = 0;
        for (var i = 0; i < 2; i++)
            Assert.Equal(42, await tenantCache.GetOrCreateAsync("k", [CacheRegion.Catalogue], false, _ => { calls++; return Task.FromResult(42); }, CancellationToken.None));
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task CacheEntriesAreKeyedByTenantAndRegionVersion()
    {
        var options = Options.Create(new CachingOptions());
        var availability = new CacheAvailability(options, TimeProvider.System);
        var store = new MemoryDistributedCache(Options.Create(new Microsoft.Extensions.Caching.Memory.MemoryDistributedCacheOptions()));
        var cache = new RedisCacheService(store, availability, NullLogger<RedisCacheService>.Instance);

        async Task<string> ReadAsync(Guid tenant, string value)
        {
            var context = new TenantContext();
            context.Initialize(tenant, Guid.NewGuid(), Guid.NewGuid());
            return await new TenantCache(cache, new TenantCacheVersions(cache, options), availability, context, options)
                .GetOrCreateAsync("same-key", [CacheRegion.Pricing], false, _ => Task.FromResult(value), CancellationToken.None);
        }

        var (one, two) = (Guid.NewGuid(), Guid.NewGuid());
        Assert.Equal("first", await ReadAsync(one, "first"));
        Assert.Equal("first", await ReadAsync(one, "ignored"));
        Assert.Equal("second", await ReadAsync(two, "second"));

        // Bumping the tenant's region version makes earlier entries unreachable.
        await new TenantCacheVersions(cache, options).BumpAsync(CacheRegion.Pricing, one, CancellationToken.None);
        Assert.Equal("fresh", await ReadAsync(one, "fresh"));
        Assert.Equal("second", await ReadAsync(two, "ignored"));
    }

    // ---------------------------------------------------------------- outbox and notifications

    [Fact]
    public async Task OrderEventsAreWrittenWithTheChangeAndNotifyConfirmersOnce()
    {
        var s = await SetupAsync("outbox-order");
        var manager = await fixture.CreateUserAsync("outbox-manager");
        await fixture.AddMemberAsync(s.Owner.TenantId, manager.UserId, "shop_manager");
        using var owner = fixture.Client(s.Owner.Token);
        using var managerClient = fixture.Client(fixture.Token(manager, s.Owner.TenantId, s.Owner.ShopId));

        var orderId = await DraftAsync(owner, s, 2m);
        await ReadAsync(await owner.PostAsJsonAsync($"/api/v1/orders/{orderId}/submit", new { }), HttpStatusCode.OK);

        // One outbox event per status history row, written in the same transaction, each with its own idempotency key.
        var history = await Scalar<long>($"SELECT count(*) FROM order_status_history WHERE order_id = '{orderId}'");
        Assert.Equal(history, await Scalar<long>($"SELECT count(*) FROM outbox_messages WHERE tenant_id = '{s.Owner.TenantId}' AND event_type = 'orders.status_changed' AND payload->>'orderId' = '{orderId}'"));
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) - count(DISTINCT idempotency_key) FROM outbox_messages WHERE tenant_id = '{s.Owner.TenantId}'"));

        await DispatchAsync();
        var inbox = await GetAsync(managerClient, "/api/v1/notifications");
        var item = Assert.Single(inbox["items"]!.AsArray());
        Assert.Equal("order_status", item!["category"]!.GetValue<string>());
        Assert.Contains("needs confirmation", item["title"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal($"/orders/{orderId}", item["link"]!.GetValue<string>());
        // The owner submitted it, so the owner is not told about their own action.
        Assert.Equal(0, (await GetAsync(owner, "/api/v1/notifications/unread-count"))["unreadCount"]!.GetValue<int>());

        // Handling the same event again (at-least-once delivery) never duplicates the notification.
        var message = await LoadMessageAsync($"tenant_id = '{s.Owner.TenantId}' AND event_type = 'orders.status_changed' AND payload->>'newStatus' = 'pending_confirmation'");
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var handler = scope.ServiceProvider.GetServices<IOutboxMessageHandler>().Single(h => h.EventType == OutboxEventTypes.OrderStatusChanged);
            await handler.HandleAsync(message, CancellationToken.None);
        }
        Assert.Equal(1, (await GetAsync(managerClient, "/api/v1/notifications/unread-count"))["unreadCount"]!.GetValue<int>());

        var read = await ReadAsync(await managerClient.PostAsJsonAsync($"/api/v1/notifications/{Id(item, "notificationId")}/read", new { }), HttpStatusCode.OK);
        Assert.NotNull(read["readAt"]);
        Assert.Equal(0, (await GetAsync(managerClient, "/api/v1/notifications/unread-count"))["unreadCount"]!.GetValue<int>());

        // Another person cannot read someone else's notification.
        Assert.Equal(HttpStatusCode.NotFound, (await owner.PostAsJsonAsync($"/api/v1/notifications/{Id(item, "notificationId")}/read", new { })).StatusCode);
    }

    [Fact]
    public async Task PreferencesTurnNotificationsOffAndNeedSettingsPermission()
    {
        var s = await SetupAsync("prefs");
        var manager = await fixture.CreateUserAsync("prefs-manager");
        await fixture.AddMemberAsync(s.Owner.TenantId, manager.UserId, "shop_manager");
        var staff = await fixture.CreateUserAsync("prefs-staff");
        await fixture.AddMemberAsync(s.Owner.TenantId, staff.UserId, "sales_staff");
        using var owner = fixture.Client(s.Owner.Token);
        using var managerClient = fixture.Client(fixture.Token(manager, s.Owner.TenantId, s.Owner.ShopId));
        using var staffClient = fixture.Client(fixture.Token(staff, s.Owner.TenantId, s.Owner.ShopId));

        var defaults = await GetArrayAsync(owner, "/api/v1/notifications/preferences");
        Assert.Equal(10, defaults.Count);
        Assert.All(defaults, p => Assert.True(p!["inAppEnabled"]!.GetValue<bool>() && !p["emailEnabled"]!.GetValue<bool>() && p["isDefault"]!.GetValue<bool>()));
        Assert.Equal(HttpStatusCode.Forbidden, (await staffClient.GetAsync("/api/v1/notifications/preferences")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PutAsJsonAsync("/api/v1/notifications/preferences", new { items = new[] { new { category = "nope", inAppEnabled = true, emailEnabled = false } } })).StatusCode);

        var updated = await ReadAsync(await owner.PutAsJsonAsync("/api/v1/notifications/preferences", new
        {
            items = new[] { new { category = "order_status", inAppEnabled = false, emailEnabled = false } },
        }), HttpStatusCode.OK);
        Assert.False(updated.AsArray().Single(p => p!["category"]!.GetValue<string>() == "order_status")!["inAppEnabled"]!.GetValue<bool>());

        var orderId = await DraftAsync(owner, s, 1m);
        await ReadAsync(await owner.PostAsJsonAsync($"/api/v1/orders/{orderId}/submit", new { }), HttpStatusCode.OK);
        await DispatchAsync();
        Assert.Equal(0, (await GetAsync(managerClient, "/api/v1/notifications/unread-count"))["unreadCount"]!.GetValue<int>());
    }

    [Fact]
    public async Task FailedEventsAreRetriedWithBackoffThenDeadLetteredAndCanBeRetried()
    {
        var s = await fixture.OnboardAsync("dead-letter");
        await DispatchAsync();
        var id = Guid.NewGuid();
        await ApiTestFixture.ExecuteAsync($"""
            INSERT INTO outbox_messages (outbox_message_id, tenant_id, shop_id, event_type, payload, occurred_at, attempts, status)
            VALUES ('{id}', '{s.TenantId}', '{s.ShopId}', 'test.always_fails', '{EmptyJson}', now(), 0, 'pending')
            """);
        var options = new OutboxOptions { MaxAttempts = 2, RetryBaseDelaySeconds = 60, RetryMaxDelaySeconds = 600 };

        await DispatchAsync(options, new FailingHandler());
        Assert.Equal(("failed", 1), await StatusAsync(id));
        // Back-off: 60 s × 2^0 before the next attempt, so an immediate dispatch does not pick it up.
        Assert.True(await Scalar<bool>($"SELECT next_attempt_at BETWEEN now() + interval '50 seconds' AND now() + interval '70 seconds' FROM outbox_messages WHERE outbox_message_id = '{id}'"));
        await DispatchAsync(options, new FailingHandler());
        Assert.Equal(("failed", 1), await StatusAsync(id));

        await ApiTestFixture.ExecuteAsync($"UPDATE outbox_messages SET next_attempt_at = now() - interval '1 second' WHERE outbox_message_id = '{id}'");
        await DispatchAsync(options, new FailingHandler());
        Assert.Equal(("dead_letter", 2), await StatusAsync(id));
        Assert.True(await Scalar<bool>($"SELECT dead_lettered_at IS NOT NULL AND last_error LIKE 'InvalidOperationException%' FROM outbox_messages WHERE outbox_message_id = '{id}'"));

        // The business sees it in the monitor and sends it back to the queue with fresh attempts.
        using var client = fixture.Client(s.Token);
        var summary = await GetAsync(client, "/api/v1/background/summary");
        Assert.Contains(summary["recentFailures"]!.AsArray(), x => Id(x!, "outboxMessageId") == id);
        var dead = await GetAsync(client, "/api/v1/background/events?status=dead_letter");
        Assert.Equal(1, dead["totalCount"]!.GetValue<int>());
        var retried = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/background/events/{id}/retry", new { }), HttpStatusCode.OK);
        Assert.Equal("pending", retried["status"]!.GetValue<string>());
        Assert.Equal(("pending", 0), await StatusAsync(id));
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/v1/background/events/{id}/retry", new { })).StatusCode);

        // Another business cannot see or retry it.
        var other = await fixture.OnboardAsync("dead-letter-other");
        using var otherClient = fixture.Client(other.Token);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.PostAsJsonAsync($"/api/v1/background/events/{id}/retry", new { })).StatusCode);
        await ApiTestFixture.ExecuteAsync($"DELETE FROM outbox_messages WHERE outbox_message_id = '{id}'");
    }

    [Fact]
    public async Task ClaimsNeverOverlapAndExpiredLeasesAreRecoveredAfterACrash()
    {
        var s = await fixture.OnboardAsync("lease");
        await DispatchAsync();
        var ids = Enumerable.Range(0, 6).Select(_ => Guid.NewGuid()).ToList();
        foreach (var id in ids)
        {
            await ApiTestFixture.ExecuteAsync($"""
                INSERT INTO outbox_messages (outbox_message_id, tenant_id, shop_id, event_type, payload, occurred_at, attempts, status)
                VALUES ('{id}', '{s.TenantId}', '{s.ShopId}', 'test.lease', '{EmptyJson}', now(), 0, 'pending')
                """);
        }

        // Two workers claiming at the same time get disjoint messages (SKIP LOCKED): no duplicate processing.
        await using var dbA = AppDb();
        await using var dbB = AppDb();
        var claims = await Task.WhenAll(
            new OutboxStore(dbA).ClaimAsync(3, "worker-a", TimeSpan.FromMinutes(5), 5, CancellationToken.None),
            new OutboxStore(dbB).ClaimAsync(3, "worker-b", TimeSpan.FromMinutes(5), 5, CancellationToken.None));
        var claimed = claims.SelectMany(c => c).Select(m => m.OutboxMessageId).Where(ids.Contains).ToList();
        Assert.Equal(claimed.Count, claimed.Distinct().Count());

        // Worker A "crashes" holding a message; until its lease expires nobody else gets it.
        var held = claims[0].Concat(claims[1]).First(m => ids.Contains(m.OutboxMessageId));
        var holder = claims[0].Contains(held) ? "worker-a" : "worker-b";
        await using var dbC = AppDb();
        var storeC = new OutboxStore(dbC);
        Assert.DoesNotContain(await storeC.ClaimAsync(50, "worker-c", TimeSpan.FromMinutes(5), 5, CancellationToken.None), m => m.OutboxMessageId == held.OutboxMessageId);

        await ApiTestFixture.ExecuteAsync($"UPDATE outbox_messages SET locked_until = now() - interval '1 second' WHERE outbox_message_id = '{held.OutboxMessageId}'");
        var recovered = Assert.Single(await storeC.ClaimAsync(50, "worker-c", TimeSpan.FromMinutes(5), 5, CancellationToken.None), m => m.OutboxMessageId == held.OutboxMessageId);
        Assert.Equal(2, recovered.Attempts);

        // The crashed worker's late completion is refused; the new owner's is accepted.
        Assert.False(await new OutboxStore(holder == "worker-a" ? dbA : dbB).MarkProcessedAsync(held.OutboxMessageId, holder, 5, CancellationToken.None));
        Assert.True(await storeC.MarkProcessedAsync(held.OutboxMessageId, "worker-c", 5, CancellationToken.None));
        Assert.Equal(("processed", 2), await StatusAsync(held.OutboxMessageId));

        // A message whose lease expires after its last allowed attempt is dead-lettered rather than retried forever.
        var last = ids.First(id => id != held.OutboxMessageId);
        await ApiTestFixture.ExecuteAsync($"UPDATE outbox_messages SET status = 'processing', attempts = 5, locked_by = 'gone', locked_until = now() - interval '1 second' WHERE outbox_message_id = '{last}'");
        Assert.DoesNotContain(await storeC.ClaimAsync(50, "worker-c", TimeSpan.FromMinutes(5), 5, CancellationToken.None), m => m.OutboxMessageId == last);
        Assert.Equal(("dead_letter", 5), await StatusAsync(last));
        await ApiTestFixture.ExecuteAsync($"DELETE FROM outbox_messages WHERE event_type = 'test.lease'");
    }

    // ---------------------------------------------------------------- scheduled jobs

    [Fact]
    public async Task AScheduledPeriodRunsOnceAcrossWorkersAndFailedRunsAreRetried()
    {
        var job = new CountingJob($"test-job-{Guid.NewGuid():N}");
        var runnerA = Runner(job);
        var runnerB = Runner(job);
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);

        var outcomes = await Task.WhenAll(runnerA.RunAsync(job, "2026-12-09", today, now, CancellationToken.None), runnerB.RunAsync(job, "2026-12-09", today, now, CancellationToken.None));
        Assert.Single(outcomes, o => o.Claimed);
        Assert.Equal(1, job.Runs);
        Assert.False((await runnerA.RunAsync(job, "2026-12-09", today, now, CancellationToken.None)).Claimed);
        Assert.Equal(("succeeded", 1), await RunStatusAsync(job.Name, "2026-12-09"));

        // A failed run is not retried straight away (back-off), then is, until the attempt limit.
        job.Fail = true;
        var failed = await runnerA.RunAsync(job, "2026-12-10", today, now, CancellationToken.None);
        Assert.True(failed.Claimed && !failed.Succeeded);
        Assert.False((await runnerB.RunAsync(job, "2026-12-10", today, now, CancellationToken.None)).Claimed);
        await ApiTestFixture.ExecuteAsync($"UPDATE scheduled_job_runs SET finished_at = now() - interval '1 hour' WHERE job_name = '{job.Name}'");
        job.Fail = false;
        Assert.True((await runnerB.RunAsync(job, "2026-12-10", today, now, CancellationToken.None)).Succeeded);
        Assert.Equal(("succeeded", 2), await RunStatusAsync(job.Name, "2026-12-10"));

        // A run left "running" by a crashed worker is taken over once it is stale.
        await ApiTestFixture.ExecuteAsync($"INSERT INTO scheduled_job_runs (scheduled_job_run_id, job_name, run_key, status, attempts, worker_id, started_at) VALUES (gen_random_uuid(), '{job.Name}', 'stale', 'running', 1, 'gone', now() - interval '2 hours')");
        Assert.True((await runnerA.RunAsync(job, "stale", today, now, CancellationToken.None)).Succeeded);
    }

    [Fact]
    public void DailyJobsAreDueOncePerLocalDayAfterTheirTime()
    {
        var job = new CountingJob("due-test") { DailyAt = "09:00" };
        var runner = Runner(job);
        // 03:00 UTC is 08:30 in India: not yet due. 04:00 UTC is 09:30: due, keyed by the Indian date.
        Assert.Null(runner.DuePeriod(job, new DateTimeOffset(2026, 12, 9, 3, 0, 0, TimeSpan.Zero)));
        Assert.Equal("2026-12-09", runner.DuePeriod(job, new DateTimeOffset(2026, 12, 9, 4, 0, 0, TimeSpan.Zero))!.Value.RunKey);
        // 19:00 UTC is 00:30 the next day in India, before 09:00 there; 04:00 UTC that day is due again, with a new key.
        Assert.Null(runner.DuePeriod(job, new DateTimeOffset(2026, 12, 9, 19, 0, 0, TimeSpan.Zero)));
        Assert.Equal("2026-12-10", runner.DuePeriod(job, new DateTimeOffset(2026, 12, 10, 4, 0, 0, TimeSpan.Zero))!.Value.RunKey);

        var hourly = new CountingJob("hourly-test") { Interval = 60 };
        Assert.Equal("2026-12-09T04:00Z", Runner(hourly).DuePeriod(hourly, new DateTimeOffset(2026, 12, 9, 4, 59, 0, TimeSpan.Zero))!.Value.RunKey);
    }

    [Fact]
    public async Task PaymentReminderAndOverdueJobsNotifyStaffAndEmailCustomersOncePerDay()
    {
        var s = await SetupAsync("reminders", customerEmail: "asha.traders@example.com");
        using var client = fixture.Client(s.Owner.Token);
        var orderId = await DraftAsync(client, s, 2m);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{orderId}/submit", new { }), HttpStatusCode.OK);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{orderId}/confirm", new { remark = "OK" }), HttpStatusCode.OK);
        var invoiceId = Id(await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{orderId}/invoices", new { }), HttpStatusCode.Created), "invoiceId");
        // Issued invoices cannot be changed, so the jobs run "two weeks later": the 7-day terms make it 7 days overdue.
        Assert.Equal(s.Today.AddDays(7), DateOnly.Parse((await GetAsync(client, $"/api/v1/invoices/{invoiceId}"))["dueDate"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture));
        await ReadAsync(await client.PutAsJsonAsync("/api/v1/notifications/preferences", new
        {
            items = new[] { new { category = "payment_reminder", inAppEnabled = true, emailEnabled = true } },
        }), HttpStatusCode.OK);

        var jobs = fixture.Factory.Services.GetServices<IScheduledJob>().ToList();
        var context = new ScheduledJobContext("test", s.Today.AddDays(14), DateTimeOffset.UtcNow.AddDays(14));
        for (var i = 0; i < 2; i++)
        {
            await jobs.OfType<PaymentReminderJob>().Single().RunAsync(context, CancellationToken.None);
            await jobs.OfType<OverdueInvoiceJob>().Single().RunAsync(context, CancellationToken.None);
        }

        var inbox = (await GetAsync(client, "/api/v1/notifications?pageSize=50"))["items"]!.AsArray();
        Assert.Single(inbox, n => n!["category"]!.GetValue<string>() == "payment_reminder");
        var overdue = Assert.Single(inbox, n => n!["category"]!.GetValue<string>() == "overdue_invoices");
        Assert.StartsWith("1 overdue invoice", overdue!["title"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM email_messages WHERE tenant_id = '{s.Owner.TenantId}' AND recipient_email = 'asha.traders@example.com' AND status = 'sent' AND subject LIKE 'Payment overdue%'"));
        // E-mail is off for overdue summaries, so none were queued for them.
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM email_messages WHERE tenant_id = '{s.Owner.TenantId}' AND category = 'overdue_invoices'"));
    }

    [Fact]
    public async Task CleanupRemovesOnlyExpiredOperationalData()
    {
        var s = await fixture.OnboardAsync("cleanup");
        var (old, recent) = (Guid.NewGuid(), Guid.NewGuid());
        await ApiTestFixture.ExecuteAsync($"""
            INSERT INTO outbox_messages (outbox_message_id, tenant_id, shop_id, event_type, payload, occurred_at, processed_at, attempts, status)
            VALUES ('{old}', '{s.TenantId}', '{s.ShopId}', 'test.cleanup', '{EmptyJson}', now() - interval '40 days', now() - interval '40 days', 1, 'processed'),
                   ('{recent}', '{s.TenantId}', '{s.ShopId}', 'test.cleanup', '{EmptyJson}', now() - interval '1 day', now() - interval '1 day', 1, 'processed');
            """);
        var job = fixture.Factory.Services.GetServices<IScheduledJob>().OfType<ExpiredDataCleanupJob>().Single();
        Assert.True(await job.RunAsync(new ScheduledJobContext("test", DateOnly.FromDateTime(DateTime.UtcNow), DateTimeOffset.UtcNow), CancellationToken.None) >= 1);
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM outbox_messages WHERE outbox_message_id = '{old}'"));
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM outbox_messages WHERE outbox_message_id = '{recent}'"));
        await ApiTestFixture.ExecuteAsync("DELETE FROM outbox_messages WHERE event_type = 'test.cleanup'");
    }

    // ---------------------------------------------------------------- monitoring

    [Fact]
    public async Task WorkerHealthFollowsHeartbeatsAndTheSystemMonitorNeedsItsPermission()
    {
        using var anonymous = fixture.Client();
        await ApiTestFixture.ExecuteAsync("DELETE FROM worker_instances");
        Assert.Contains("Degraded", await anonymous.GetStringAsync("/health/background"), StringComparison.Ordinal);

        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<BackgroundStore>().HeartbeatAsync("test-worker", "test-host", 1, DateTimeOffset.UtcNow, CancellationToken.None);
        Assert.Contains("Healthy", await anonymous.GetStringAsync("/health/background"), StringComparison.Ordinal);

        var s = await fixture.OnboardAsync("monitor");
        using var owner = fixture.Client(s.Token);
        Assert.True((await GetAsync(owner, "/api/v1/background/summary"))["workerOnline"]!.GetValue<bool>());
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync("/api/v1/system/background")).StatusCode);

        var admin = await fixture.CreateUserAsync("monitor-admin");
        await fixture.AddMemberAsync(s.TenantId, admin.UserId, "saas_admin");
        using var adminClient = fixture.Client(fixture.Token(admin, s.TenantId, s.ShopId));
        var system = await GetAsync(adminClient, "/api/v1/system/background");
        Assert.Contains(system["workers"]!.AsArray(), w => w!["workerId"]!.GetValue<string>() == "test-worker" && w["isAlive"]!.GetValue<bool>());
        Assert.Equal(6, system["jobs"]!.AsArray().Count);

        var staff = await fixture.CreateUserAsync("monitor-staff");
        await fixture.AddMemberAsync(s.TenantId, staff.UserId, "sales_staff");
        using var staffClient = fixture.Client(fixture.Token(staff, s.TenantId, s.ShopId));
        Assert.Equal(HttpStatusCode.Forbidden, (await staffClient.GetAsync("/api/v1/background/summary")).StatusCode);
        await ApiTestFixture.ExecuteAsync("DELETE FROM worker_instances");
    }

    // ---------------------------------------------------------------- helpers

    private ScheduledJobRunner Runner(IScheduledJob job) => new(
        fixture.Factory.Services.GetRequiredService<IServiceScopeFactory>(), [job], Options.Create(new ScheduleOptions()), new WorkerIdentity(), NullLogger<ScheduledJobRunner>.Instance);

    private static VyaparDbContext AppDb() =>
        new(new DbContextOptionsBuilder<VyaparDbContext>().UseNpgsql(ApiTestFixture.AppConnectionString).Options, new TenantContext());

    /// <summary>Runs the worker's dispatch, as the application role without tenant context, with the registered handlers.</summary>
    private async Task DispatchAsync(OutboxOptions? options = null, IOutboxMessageHandler? only = null)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        IEnumerable<IOutboxMessageHandler> handlers = only is null ? scope.ServiceProvider.GetServices<IOutboxMessageHandler>().ToList() : [only];
        await using var db = AppDb();
        var dispatcher = new OutboxDispatcher(new OutboxStore(db), handlers, Options.Create(options ?? new OutboxOptions()), new WorkerIdentity(), NullLogger<OutboxDispatcher>.Instance);
        while (await dispatcher.DispatchAsync(100, CancellationToken.None) > 0) { }
    }

    private static async Task<OutboxMessage> LoadMessageAsync(string where)
    {
        await using var connection = new NpgsqlConnection(ApiTestFixture.Connection);
        await connection.OpenAsync();
        await using var reader = await new NpgsqlCommand($"SELECT outbox_message_id, tenant_id, shop_id, event_type, payload::text FROM outbox_messages WHERE {where} LIMIT 1", connection).ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return new OutboxMessage
        {
            OutboxMessageId = reader.GetGuid(0), TenantId = reader.GetGuid(1), ShopId = reader.GetGuid(2), EventType = reader.GetString(3), Payload = reader.GetString(4),
        };
    }

    private static async Task<(string Status, int Attempts)> StatusAsync(Guid id)
    {
        await using var connection = new NpgsqlConnection(ApiTestFixture.Connection);
        await connection.OpenAsync();
        await using var reader = await new NpgsqlCommand($"SELECT status, attempts FROM outbox_messages WHERE outbox_message_id = '{id}'", connection).ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return (reader.GetString(0), reader.GetInt32(1));
    }

    private static async Task<(string Status, int Attempts)> RunStatusAsync(string job, string key)
    {
        await using var connection = new NpgsqlConnection(ApiTestFixture.Connection);
        await connection.OpenAsync();
        await using var reader = await new NpgsqlCommand($"SELECT status, attempts FROM scheduled_job_runs WHERE job_name = '{job}' AND run_key = '{key}'", connection).ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return (reader.GetString(0), reader.GetInt32(1));
    }

    private static async Task<T> Scalar<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(ApiTestFixture.Connection);
        await connection.OpenAsync();
        return (T)(await new NpgsqlCommand(sql, connection).ExecuteScalarAsync())!;
    }

    private static List<string> Names(JsonArray tree) => tree.Select(x => x!["categoryName"]!.GetValue<string>()).ToList();

    private static Guid Id(JsonNode node, string property) => node[property]!.GetValue<Guid>();

    private static async Task<Guid> DraftAsync(HttpClient client, Setup s, decimal quantity) =>
        Id(await ReadAsync(await client.PostAsJsonAsync("/api/v1/orders", new
        {
            customerId = s.CustomerId, fulfillmentType = "collection", placeOfSupplyState = "Maharashtra",
            items = new[] { new { productSkuId = s.SkuId, quantity } },
        }), HttpStatusCode.Created), "orderId");

    private async Task<Setup> SetupAsync(string label, string? customerEmail = null)
    {
        var owner = await fixture.OnboardAsync(label);
        using var client = fixture.Client(owner.Token);
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/shops/{owner.ShopId}/settings", new
        {
            general = new { displayName = "Sharma Kirana", defaultLanguage = "en", timeZone = "Asia/Kolkata", dateFormat = "dd-MM-yyyy", currencyCode = "INR" },
            billing = new { invoiceFooterText = "Thank you", showLogoOnInvoice = false, defaultPaymentTermsDays = 7 },
            tax = new { gstEnabled = false, gstCalculationMode = "exclusive", businessGstin = (string?)null },
            orders = new { orderNumberPrefix = "ORD-", priceLockMode = "at_confirmation", requireOwnerConfirmation = true, allowPartialFulfillment = false },
            inventory = new { inventoryEnabled = false, allowNegativeStock = false },
        }), HttpStatusCode.OK);
        var customerId = Id(await ReadAsync(await client.PostAsJsonAsync("/api/v1/customers", new
        {
            customerName = "Asha Traders", mobileNumber = "+919811100001", email = customerEmail, customerTypeId = RetailType, billingAddressLine1 = "5 Station Road",
            city = "Pune", state = "Maharashtra", country = "India", pinCode = "411002",
        }), HttpStatusCode.Created), "customerId");
        var category = await ReadAsync(await client.PostAsJsonAsync("/api/v1/product-categories", new { categoryName = "Background Grains" }), HttpStatusCode.Created);
        var productId = Id(await ReadAsync(await client.PostAsJsonAsync("/api/v1/products", new
        {
            productName = "Background Rice", productCategoryId = Id(category, "productCategoryId"), baseUnitId = Kg,
        }), HttpStatusCode.Created), "productId");
        var packaging = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/products/{productId}/packaging", new
        {
            packagingType = "fixed", sellingUnitId = Packet, packQuantity = 1m, packUnitId = Kg,
        }), HttpStatusCode.Created);
        var skuId = Id(await ReadAsync(await client.PostAsJsonAsync($"/api/v1/products/{productId}/skus", new
        {
            productPackagingOptionId = Id(packaging, "productPackagingOptionId"), skuCode = "BG-RICE-1KG",
        }), HttpStatusCode.Created), "productSkuId");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata")).DateTime);
        var priceListId = Id(await ReadAsync(await client.PostAsJsonAsync("/api/v1/price-lists", new
        {
            priceListName = "Background retail", priceListType = "retail", isDefault = true,
        }), HttpStatusCode.Created), "priceListId");
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/price-lists/{priceListId}/items", new
        {
            productSkuId = skuId, sellingPrice = 100m, reason = "Launch price",
        }), HttpStatusCode.OK);
        return new Setup(owner, today, customerId, skuId, priceListId);
    }

    private sealed record Setup(OnboardedOwner Owner, DateOnly Today, Guid CustomerId, Guid SkuId, Guid PriceListId);

    private sealed class FailingHandler : IOutboxMessageHandler
    {
        public string EventType => "test.always_fails";

        public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken) => throw new InvalidOperationException("Simulated handler failure");
    }

    private sealed class CountingJob(string name) : IScheduledJob
    {
        private int runs;

        public string Name => name;
        public string? DailyAt { get; init; }
        public int? Interval { get; init; }
        public string? DefaultDailyAt => DailyAt;
        public int? DefaultIntervalMinutes => Interval;
        public bool Fail { get; set; }
        public int Runs => runs;

        public async Task<int> RunAsync(ScheduledJobContext context, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref runs);
            await Task.Delay(200, cancellationToken);
            if (Fail) throw new InvalidOperationException("Simulated job failure");
            return 1;
        }
    }

    private sealed class FailingDistributedCache : IDistributedCache
    {
        private static InvalidOperationException Down() => new InvalidOperationException("Redis is down");
        public byte[]? Get(string key) => throw Down();
        public Task<byte[]?> GetAsync(string key, CancellationToken token = default) => throw Down();
        public void Refresh(string key) => throw Down();
        public Task RefreshAsync(string key, CancellationToken token = default) => throw Down();
        public void Remove(string key) => throw Down();
        public Task RemoveAsync(string key, CancellationToken token = default) => throw Down();
        public void Set(string key, byte[] value, DistributedCacheEntryOptions options) => throw Down();
        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default) => throw Down();
    }
}
