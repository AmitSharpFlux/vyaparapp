using System.Diagnostics;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Vyapar.Application.Notifications;
using Vyapar.Application.Reports;
using Vyapar.Application.Storage;
using Vyapar.Domain.Entities.Billing;
using Vyapar.Domain.Entities.Notifications;
using Vyapar.Domain.Entities.Orders;
using Vyapar.Infrastructure.Configuration;
using Vyapar.Infrastructure.Notifications;
using Vyapar.Infrastructure.Persistence;

namespace Vyapar.Infrastructure.Background;

/// <summary>The period a scheduled run covers: its run key, and the local date it belongs to.</summary>
public sealed record ScheduledJobContext(string RunKey, DateOnly LocalDate, DateTimeOffset Now);

/// <summary>
/// A scheduled job. It only reads business data and publishes notifications or housekeeping changes; it never
/// performs financial actions. Every effect is idempotent (notification source keys are unique per period), so a
/// retried run never duplicates anything.
/// </summary>
public interface IScheduledJob
{
    string Name { get; }

    /// <summary>Default schedule: a local time of day (<c>HH:mm</c>) ...</summary>
    string? DefaultDailyAt { get; }

    /// <summary>... or an interval in minutes.</summary>
    int? DefaultIntervalMinutes { get; }

    /// <summary>Runs the job; returns how many items it handled.</summary>
    Task<int> RunAsync(ScheduledJobContext context, CancellationToken cancellationToken);
}

public sealed record ScheduledJobOutcome(string JobName, string RunKey, bool Claimed, bool Succeeded, int Items, string? Error);

/// <summary>
/// Decides which jobs are due, claims each period exactly once across all worker instances
/// (<see cref="BackgroundStore.TryClaimRunAsync"/>), runs it and records the outcome, duration and item count.
/// </summary>
public sealed partial class ScheduledJobRunner(
    IServiceScopeFactory scopes,
    IEnumerable<IScheduledJob> jobs,
    IOptions<ScheduleOptions> options,
    WorkerIdentity identity,
    ILogger<ScheduledJobRunner> logger)
{
    public IReadOnlyList<IScheduledJob> Jobs { get; } = jobs.ToList();

    /// <summary>The run key of the current period, or null when the job is not due yet today (or is disabled).</summary>
    public (string RunKey, DateOnly LocalDate)? DuePeriod(IScheduledJob job, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(job);
        var settings = options.Value;
        settings.Jobs.TryGetValue(job.Name, out var configured);
        if (configured is { Enabled: false }) return null;
        var local = TimeZoneInfo.ConvertTime(now, settings.Zone());
        var localDate = DateOnly.FromDateTime(local.DateTime);
        var interval = configured?.IntervalMinutes ?? (configured?.DailyAt is null ? job.DefaultIntervalMinutes : null);
        if (interval is > 0)
        {
            var bucket = now.ToUnixTimeSeconds() / 60 / interval.Value * interval.Value;
            return (DateTimeOffset.FromUnixTimeSeconds(bucket * 60).ToString("yyyy-MM-dd'T'HH:mm'Z'", CultureInfo.InvariantCulture), localDate);
        }

        var dailyAt = configured?.DailyAt ?? job.DefaultDailyAt;
        if (dailyAt is null || !TimeOnly.TryParseExact(dailyAt, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var at)) return null;
        return TimeOnly.FromDateTime(local.DateTime) < at ? null : (localDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), localDate);
    }

    /// <summary>Runs every job that is due at <paramref name="now"/> and not yet claimed for its period.</summary>
    public async Task<IReadOnlyList<ScheduledJobOutcome>> RunDueAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var outcomes = new List<ScheduledJobOutcome>();
        foreach (var job in Jobs)
        {
            if (DuePeriod(job, now) is not { } period) continue;
            outcomes.Add(await RunAsync(job, period.RunKey, period.LocalDate, now, cancellationToken));
        }

        return outcomes;
    }

    /// <summary>Claims and runs one period of a job. Does nothing when another worker already holds or finished it.</summary>
    public async Task<ScheduledJobOutcome> RunAsync(IScheduledJob job, string runKey, DateOnly localDate, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        var settings = options.Value;
        Guid? runId;
        await using (var scope = scopes.CreateAsyncScope())
        {
            runId = await scope.ServiceProvider.GetRequiredService<BackgroundStore>()
                .TryClaimRunAsync(job.Name, runKey, identity.WorkerId, Math.Max(1, settings.MaxAttempts), Math.Max(1, settings.StaleRunMinutes), cancellationToken);
        }

        if (runId is null) return new ScheduledJobOutcome(job.Name, runKey, false, false, 0, null);

        var timer = Stopwatch.StartNew();
        int items = 0;
        string? error = null;
        try
        {
            items = await job.RunAsync(new ScheduledJobContext(runKey, localDate, now), cancellationToken);
            JobSucceeded(logger, job.Name, runKey, items, timer.ElapsedMilliseconds);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            error = $"{ex.GetType().Name}: {ex.Message}";
            JobFailed(logger, ex, job.Name, runKey);
        }

        await using (var scope = scopes.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<BackgroundStore>().FinishRunAsync(
                runId.Value, identity.WorkerId, error is null, items, (int)Math.Min(int.MaxValue, timer.ElapsedMilliseconds), error, CancellationToken.None);
        }

        return new ScheduledJobOutcome(job.Name, runKey, true, error is null, items, error);
    }

    [LoggerMessage(EventId = 3100, Level = LogLevel.Information, Message = "Scheduled job {JobName} ({RunKey}) handled {Items} items in {DurationMs} ms")]
    private static partial void JobSucceeded(ILogger logger, string jobName, string runKey, int items, long durationMs);

    [LoggerMessage(EventId = 3101, Level = LogLevel.Error, Message = "Scheduled job {JobName} ({RunKey}) failed; it is retried with back-off up to the attempt limit")]
    private static partial void JobFailed(ILogger logger, Exception exception, string jobName, string runKey);
}

/// <summary>Shared plumbing for jobs that work shop by shop.</summary>
public abstract partial class PerShopJob(IServiceScopeFactory scopes, TenantWorkRunner runner, IOptions<ScheduleOptions> schedule, ILogger logger) : IScheduledJob
{
    public abstract string Name { get; }
    public virtual string? DefaultDailyAt => null;
    public virtual int? DefaultIntervalMinutes => null;

    protected TenantWorkRunner Runner => runner;

    public async Task<int> RunAsync(ScheduledJobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        List<ActiveShop> shops;
        await using (var scope = scopes.CreateAsyncScope())
            shops = await scope.ServiceProvider.GetRequiredService<BackgroundStore>().ActiveShopsAsync(cancellationToken);

        var items = 0;
        var failures = 0;
        Exception? first = null;
        foreach (var shop in shops)
        {
            try
            {
                items += await RunForShopAsync(shop, LocalDate(shop, context), context, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                // One shop's failure must not stop the others; the run is failed afterwards so it is retried, and the
                // shops that already succeeded are not affected twice because every effect is keyed by period.
                failures++;
                first ??= ex;
                ShopFailed(logger, ex, Name, shop.TenantId, shop.ShopId);
            }
        }

        if (first is not null) throw new InvalidOperationException($"{failures} of {shops.Count} shops failed.", first);
        return items;
    }

    /// <summary>The shop's own time zone (its setting), falling back to the scheduler's zone.</summary>
    protected TimeZoneInfo ZoneOf(ActiveShop shop)
    {
        ArgumentNullException.ThrowIfNull(shop);
        if (string.IsNullOrWhiteSpace(shop.TimeZone)) return schedule.Value.Zone();
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(shop.TimeZone);
        }
        catch (TimeZoneNotFoundException)
        {
            return schedule.Value.Zone();
        }
    }

    private DateOnly LocalDate(ActiveShop shop, ScheduledJobContext context) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(context.Now, ZoneOf(shop)).DateTime);

    /// <summary>The UTC instant a local date starts at in the shop's zone.</summary>
    protected DateTimeOffset StartOfDayUtc(ActiveShop shop, DateOnly date)
    {
        var zone = ZoneOf(shop);
        var local = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
    }

    protected abstract Task<int> RunForShopAsync(ActiveShop shop, DateOnly today, ScheduledJobContext context, CancellationToken cancellationToken);

    protected static string Money(decimal value) => "₹" + value.ToString("N2", CultureInfo.GetCultureInfo("en-IN"));

    protected static string Day(DateOnly value) => value.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);

    protected static string Count(int value) => value.ToString(CultureInfo.InvariantCulture);

    [LoggerMessage(EventId = 3102, Level = LogLevel.Warning, Message = "Scheduled job {JobName} failed for tenant {TenantId}, shop {ShopId}")]
    private static partial void ShopFailed(ILogger logger, Exception exception, string jobName, Guid tenantId, Guid shopId);
}

/// <summary>
/// Daily payment reminders: e-mails each customer with an e-mail address about invoices due soon or overdue (when
/// the shop enabled e-mail for payment reminders) and tells the payment staff how many reminders went out.
/// Overdue invoices are reminded again every <see cref="ReminderOptions.RepeatEveryDays"/> days.
/// </summary>
public sealed class PaymentReminderJob(IServiceScopeFactory scopes, TenantWorkRunner runner, IOptions<ScheduleOptions> schedule, IOptions<ReminderOptions> reminders, ILogger<PaymentReminderJob> logger)
    : PerShopJob(scopes, runner, schedule, logger)
{
    public const string JobName = "payment-reminders";
    public override string Name => JobName;
    public override string? DefaultDailyAt => "09:00";

    protected override async Task<int> RunForShopAsync(ActiveShop shop, DateOnly today, ScheduledJobContext context, CancellationToken cancellationToken)
    {
        var settings = reminders.Value;
        var horizon = today.AddDays(Math.Max(0, settings.DueSoonDays));
        var repeat = Math.Max(1, settings.RepeatEveryDays);
        var result = await Runner.PublishAsync(shop.TenantId, shop.ShopId, async (db, ct) =>
        {
            var open = await db.Invoices.AsNoTracking()
                .Where(i => i.ShopId == shop.ShopId && i.Status == InvoiceStatuses.Issued && i.OutstandingAmount > 0
                    && (i.PaymentStatus == InvoicePaymentStatuses.Unpaid || i.PaymentStatus == InvoicePaymentStatuses.PartiallyPaid)
                    && i.DueDate <= horizon)
                .Select(i => new { i.InvoiceId, i.InvoiceNumber, i.CustomerId, i.CustomerNameSnapshot, i.DueDate, i.OutstandingAmount })
                .ToListAsync(ct);
            var due = open.Where(i => i.DueDate >= today || (today.DayNumber - i.DueDate.DayNumber) % repeat == 0).ToList();
            if (due.Count == 0) return [];
            var customerIds = due.Select(i => i.CustomerId).Distinct().ToList();
            var emails = await db.Customers.AsNoTracking().Where(c => customerIds.Contains(c.CustomerId) && c.IsActive && c.Email != null)
                .ToDictionaryAsync(c => c.CustomerId, c => c.Email!, ct);
            var shopName = await db.Shops.Where(s => s.ShopId == shop.ShopId).Select(s => s.ShopName).FirstAsync(ct);

            var requests = new List<NotificationRequest>();
            foreach (var invoice in due)
            {
                if (!emails.TryGetValue(invoice.CustomerId, out var email)) continue;
                var overdue = invoice.DueDate < today;
                requests.Add(new NotificationRequest(
                    shop.ShopId,
                    NotificationCategories.PaymentReminder,
                    overdue ? $"Payment overdue: invoice {invoice.InvoiceNumber}" : $"Payment due {Day(invoice.DueDate)}: invoice {invoice.InvoiceNumber}",
                    $"Dear {invoice.CustomerNameSnapshot}, {Money(invoice.OutstandingAmount)} is outstanding on invoice {invoice.InvoiceNumber} from {shopName}, "
                        + (overdue ? $"which was due on {Day(invoice.DueDate)}." : $"due on {Day(invoice.DueDate)}.") + " Please ignore this message if you have already paid.",
                    null,
                    $"payment-reminder:{invoice.InvoiceId:N}:{today:yyyyMMdd}",
                    [],
                    ExternalRecipients: [new ExternalRecipient(email, invoice.CustomerNameSnapshot)]));
            }

            var total = due.Sum(i => i.OutstandingAmount);
            requests.Add(new NotificationRequest(
                shop.ShopId,
                NotificationCategories.PaymentReminder,
                $"{due.Count} invoice{(due.Count == 1 ? "" : "s")} due for payment",
                $"{due.Count} invoice(s) totalling {Money(total)} are due within {settings.DueSoonDays} days or overdue. "
                    + $"{requests.Count} customer reminder(s) were queued (sent only when e-mail is enabled for payment reminders).",
                "/invoices?paymentStatus=unpaid",
                $"payment-reminders:{shop.ShopId:N}:{today:yyyyMMdd}",
                ["payments.record"],
                Template: NotificationText.Template(NotificationTemplateKeys.PaymentRemindersStaff,
                    ("count", Count(due.Count)), ("total", Money(total)), ("days", Count(settings.DueSoonDays)), ("queued", Count(requests.Count)))));
            return requests;
        }, cancellationToken);
        return result.InApp + result.Emails;
    }
}

/// <summary>Daily list of overdue invoices for the people who follow up on payments.</summary>
public sealed class OverdueInvoiceJob(IServiceScopeFactory scopes, TenantWorkRunner runner, IOptions<ScheduleOptions> schedule, ILogger<OverdueInvoiceJob> logger)
    : PerShopJob(scopes, runner, schedule, logger)
{
    public const string JobName = "overdue-invoices";
    public override string Name => JobName;
    public override string? DefaultDailyAt => "09:30";

    protected override async Task<int> RunForShopAsync(ActiveShop shop, DateOnly today, ScheduledJobContext context, CancellationToken cancellationToken)
    {
        var result = await Runner.PublishAsync(shop.TenantId, shop.ShopId, async (db, ct) =>
        {
            var open = db.Invoices.AsNoTracking()
                .Where(i => i.ShopId == shop.ShopId && i.Status == InvoiceStatuses.Issued && i.OutstandingAmount > 0 && i.DueDate < today
                    && (i.PaymentStatus == InvoicePaymentStatuses.Unpaid || i.PaymentStatus == InvoicePaymentStatuses.PartiallyPaid));
            var count = await open.CountAsync(ct);
            if (count == 0) return [];
            var overdue = new { Count = count, Total = await open.SumAsync(i => i.OutstandingAmount, ct), Oldest = await open.MinAsync(i => i.DueDate, ct) };
            return
            [
                new NotificationRequest(
                    shop.ShopId,
                    NotificationCategories.OverdueInvoices,
                    $"{overdue.Count} overdue invoice{(overdue.Count == 1 ? "" : "s")}",
                    $"{overdue.Count} invoice(s) with {Money(overdue.Total)} outstanding are past their due date; the oldest was due on {Day(overdue.Oldest)}.",
                    "/invoices?paymentStatus=overdue",
                    $"overdue-invoices:{shop.ShopId:N}:{today:yyyyMMdd}",
                    ["payments.view"],
                    Template: NotificationText.Template(NotificationTemplateKeys.OverdueInvoices,
                        ("count", Count(overdue.Count)), ("total", Money(overdue.Total)), ("oldest", Day(overdue.Oldest)))),
            ];
        }, cancellationToken);
        return result.InApp + result.Emails;
    }
}

/// <summary>
/// Daily low-stock summary for shops with inventory enabled. Complements the immediate alert raised when stock
/// crosses its minimum (the <c>inventory.low_stock</c> outbox event): this one also covers stock that stayed low.
/// </summary>
public sealed class LowStockCheckJob(IServiceScopeFactory scopes, TenantWorkRunner runner, IOptions<ScheduleOptions> schedule, ILogger<LowStockCheckJob> logger)
    : PerShopJob(scopes, runner, schedule, logger)
{
    public const string JobName = "low-stock-check";
    public override string Name => JobName;
    public override string? DefaultDailyAt => "08:00";

    protected override async Task<int> RunForShopAsync(ActiveShop shop, DateOnly today, ScheduledJobContext context, CancellationToken cancellationToken)
    {
        var result = await Runner.PublishAsync(shop.TenantId, shop.ShopId, async (db, ct) =>
        {
            var enabled = await db.ShopSettings.Where(s => s.ShopId == shop.ShopId).Select(s => s.InventoryEnabled).FirstOrDefaultAsync(ct);
            if (!enabled) return [];
            var low = await db.InventoryStock.AsNoTracking()
                .Where(x => x.ShopId == shop.ShopId && x.MinimumQuantity != null && x.OnHandQuantity - x.ReservedQuantity <= x.MinimumQuantity)
                .CountAsync(ct);
            if (low == 0) return [];
            return
            [
                new NotificationRequest(
                    shop.ShopId,
                    NotificationCategories.LowStock,
                    $"{low} item{(low == 1 ? " is" : "s are")} at or below minimum stock",
                    $"As of {Day(today)}, {low} stock line(s) are at or below their minimum quantity. Review and reorder.",
                    "/inventory/low-stock",
                    $"low-stock-daily:{shop.ShopId:N}:{today:yyyyMMdd}",
                    ["inventory.manage"],
                    Template: NotificationText.Template(NotificationTemplateKeys.LowStockDaily, ("count", Count(low)), ("date", Day(today)))),
            ];
        }, cancellationToken);
        return result.InApp + result.Emails;
    }
}

/// <summary>End-of-day sales summary (invoiced, collected, orders) for the people who can see reports.</summary>
public sealed class DailySalesSummaryJob(IServiceScopeFactory scopes, TenantWorkRunner runner, IOptions<ScheduleOptions> schedule, ILogger<DailySalesSummaryJob> logger)
    : PerShopJob(scopes, runner, schedule, logger)
{
    public const string JobName = "daily-sales-summary";
    public override string Name => JobName;
    public override string? DefaultDailyAt => "21:00";

    protected override async Task<int> RunForShopAsync(ActiveShop shop, DateOnly today, ScheduledJobContext context, CancellationToken cancellationToken)
    {
        var result = await Runner.PublishAsync(shop.TenantId, shop.ShopId, async (db, ct) =>
        {
            var issued = db.Invoices.AsNoTracking().Where(i => i.ShopId == shop.ShopId && i.InvoiceDate == today && i.Status == InvoiceStatuses.Issued);
            var invoices = new { Count = await issued.CountAsync(ct), Total = await issued.SumAsync(i => i.GrandTotal, ct) };
            var collected = await db.Payments.AsNoTracking()
                .Where(p => p.ShopId == shop.ShopId && p.PaymentDate == today && p.Status == PaymentStatuses.Recorded)
                .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;
            var (from, to) = (StartOfDayUtc(shop, today), StartOfDayUtc(shop, today.AddDays(1)));
            var orders = await db.Orders.AsNoTracking()
                .CountAsync(o => o.ShopId == shop.ShopId && o.CreatedAt >= from && o.CreatedAt < to && o.Status != OrderStatusCodes.Draft && o.Status != OrderStatusCodes.Cancelled, ct);
            var invoiceCount = invoices.Count;
            if (invoiceCount == 0 && collected == 0 && orders == 0) return [];
            return
            [
                new NotificationRequest(
                    shop.ShopId,
                    NotificationCategories.DailySalesSummary,
                    $"Sales summary for {Day(today)}",
                    $"Invoiced {Money(invoices.Total)} across {invoiceCount} invoice(s); collected {Money(collected)}; {orders} new order(s).",
                    "/dashboard",
                    $"daily-sales:{shop.ShopId:N}:{today:yyyyMMdd}",
                    ["reports.access"],
                    Template: NotificationText.Template(NotificationTemplateKeys.DailySales,
                        ("date", Day(today)), ("invoiced", Money(invoices.Total)), ("invoices", Count(invoiceCount)), ("collected", Money(collected)), ("orders", Count(orders)))),
            ];
        }, cancellationToken);
        return result.InApp + result.Emails;
    }
}

/// <summary>
/// Removes generated report files past their retention (the export is marked <c>expired</c>, so the user can request
/// it again) and temporary files older than <see cref="RetentionOptions.TempFileHours"/>.
/// </summary>
public sealed partial class TempFileCleanupJob(
    IServiceScopeFactory scopes,
    TenantWorkRunner runner,
    IOptions<ScheduleOptions> schedule,
    IOptions<RetentionOptions> retention,
    IOptions<FileStorageOptions> storage,
    TimeProvider clock,
    ILogger<TempFileCleanupJob> logger) : PerShopJob(scopes, runner, schedule, logger)
{
    public const string JobName = "temp-file-cleanup";

    /// <summary>Storage folder for short-lived files (under the storage root).</summary>
    public const string TempFolder = "private/tmp";

    public override string Name => JobName;
    public override int? DefaultIntervalMinutes => 60;

    protected override async Task<int> RunForShopAsync(ActiveShop shop, DateOnly today, ScheduledJobContext context, CancellationToken cancellationToken)
    {
        var cutoff = clock.GetUtcNow().AddDays(-Math.Max(1, retention.Value.ReportExportDays));
        return await Runner.RunAsync(shop.TenantId, shop.ShopId, async (services, ct) =>
        {
            var db = services.GetRequiredService<VyaparDbContext>();
            var files = services.GetRequiredService<IFileStorageService>();
            var expired = await db.ReportExports
                .Where(x => x.ShopId == shop.ShopId && (x.Status == ReportExportStatuses.Completed || x.Status == ReportExportStatuses.Failed)
                    && x.CompletedAt != null && x.CompletedAt < cutoff)
                .ToListAsync(ct);
            foreach (var export in expired)
            {
                if (export.StorageKey is not null) await files.DeleteAsync(export.StorageKey, ct);
                export.StorageKey = null;
                if (export.Status == ReportExportStatuses.Completed) export.Status = ReportExportStatuses.Expired;
            }

            await db.SaveChangesAsync(ct);
            return expired.Count;
        }, cancellationToken);
    }

    /// <summary>Deletes stale temporary files once per run, after the per-shop work.</summary>
    public int DeleteStaleTempFiles()
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetFullPath(storage.Value.LocalRootPath), TempFolder));
        if (!Directory.Exists(root)) return 0;
        var cutoff = clock.GetUtcNow().UtcDateTime.AddHours(-Math.Max(1, retention.Value.TempFileHours));
        var removed = 0;
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            try
            {
                if (File.GetLastWriteTimeUtc(file) >= cutoff) continue;
                File.Delete(file);
                removed++;
            }
            catch (IOException ex)
            {
                TempDeleteFailed(logger, ex, Path.GetFileName(file));
            }
            catch (UnauthorizedAccessException ex)
            {
                TempDeleteFailed(logger, ex, Path.GetFileName(file));
            }
        }

        return removed;
    }

    [LoggerMessage(EventId = 3103, Level = LogLevel.Warning, Message = "Could not delete temporary file {FileName}")]
    private static partial void TempDeleteFailed(ILogger logger, Exception exception, string fileName);
}

/// <summary>Deletes operational data past its retention: processed outbox messages, old notifications and e-mails, job history, expired auth tokens.</summary>
public sealed class ExpiredDataCleanupJob(IServiceScopeFactory scopes, IOptions<RetentionOptions> retention, TempFileCleanupJob tempFiles) : IScheduledJob
{
    public const string JobName = "expired-data-cleanup";
    public string Name => JobName;
    public string? DefaultDailyAt => "03:00";
    public int? DefaultIntervalMinutes => null;

    public async Task<int> RunAsync(ScheduledJobContext context, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var removed = await scope.ServiceProvider.GetRequiredService<BackgroundStore>().CleanupExpiredDataAsync(retention.Value, cancellationToken);
        return removed + tempFiles.DeleteStaleTempFiles();
    }
}
