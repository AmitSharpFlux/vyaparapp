using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Application.Inventory;
using Vyapar.Application.Reports;
using Vyapar.Application.Storage;
using Vyapar.Domain.Entities.Inventory;
using Vyapar.Domain.Entities.Reports;
using Vyapar.Infrastructure.Persistence;

namespace Vyapar.Infrastructure.Reporting;

public static class ReportExportEvents
{
    public const string Requested = "reports.export_requested";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
}

/// <summary>Outbox payload of <see cref="ReportExportEvents.Requested"/>.</summary>
public sealed record ReportExportRequested(Guid ReportExportId, Guid RequestedByUserId);

/// <summary>
/// Builds a queued export: runs the stored query under the requester's tenant and shop, writes the file to private
/// storage and records the outcome on the <see cref="ReportExport"/> row. Must run in a scope whose tenant context
/// is the export's tenant, shop and requesting user.
/// </summary>
public sealed partial class ReportExportProcessor(
    VyaparDbContext db,
    IReportEngine engine,
    IReportFileRenderer renderer,
    IFileStorageService storage,
    TimeProvider clock,
    ILogger<ReportExportProcessor> logger)
{
    /// <summary>Largest export of any format (PDF has a lower limit).</summary>
    public static int RowLimit(string format) => format == ReportFormats.Pdf ? ReportFileRenderer.MaxPdfRows : ReportLimits.MaxRows;

    public static string FileName(ReportTable table, string format)
    {
        ArgumentNullException.ThrowIfNull(table);
        var stamp = (table.From, table.To) switch
        {
            (DateOnly from, DateOnly to) => $"-{from:yyyyMMdd}-{to:yyyyMMdd}",
            (null, DateOnly to) => $"-to-{to:yyyyMMdd}",
            (DateOnly from, null) => $"-from-{from:yyyyMMdd}",
            _ => string.Empty,
        };
        return table.Key.Replace('.', '-').Replace('_', '-') + stamp + "." + format;
    }

    public static string Subtitle(string shopName, ReportTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        var period = (table.From, table.To) switch
        {
            (DateOnly from, DateOnly to) => $"{from:dd MMM yyyy} to {to:dd MMM yyyy}",
            (null, DateOnly to) => $"Up to {to:dd MMM yyyy}",
            (DateOnly from, null) => $"From {from:dd MMM yyyy}",
            _ => "Current position",
        };
        return string.Create(CultureInfo.InvariantCulture, $"{shopName} · {period} · {table.TotalCount} rows");
    }

    public async Task ProcessAsync(Guid reportExportId, CancellationToken cancellationToken)
    {
        var ct = cancellationToken;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var export = await db.ReportExports.SingleOrDefaultAsync(x => x.ReportExportId == reportExportId, ct);
        if (export is null || export.Status is ReportExportStatuses.Completed or ReportExportStatuses.Failed)
        {
            await transaction.CommitAsync(ct);
            return;
        }

        export.Status = ReportExportStatuses.Processing;
        export.StartedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        await transaction.CreateSavepointAsync("export", ct);
        string? storedKey = null;
        try
        {
            var query = JsonSerializer.Deserialize<ReportQuery>(export.ParametersJson, ReportExportEvents.Json)
                ?? throw new InvalidOperationException("The export parameters are missing.");
            // The stored query can only ever target the export's own tenant and shop.
            query = query with { TenantId = export.TenantId, ShopId = export.ShopId };
            var limit = RowLimit(export.Format);
            var table = await engine.RunAsync(export.ReportKey, query with { Page = 1, PageSize = limit }, ct);
            if (table.TotalCount > limit)
                throw new ReportExportTooLargeException(limit);

            var shopName = await db.Shops.Where(x => x.ShopId == export.ShopId).Select(x => x.ShopName).SingleAsync(ct);
            await using var buffer = new MemoryStream();
            await renderer.RenderAsync(table, export.Format, Subtitle(shopName, table), buffer, ct);
            buffer.Position = 0;
            var fileName = FileName(table, export.Format);
            storedKey = $"{IFileStorageService.PrivatePrefix}tenants/{export.TenantId:D}/shops/{export.ShopId:D}/reports/{export.ReportExportId:D}/{fileName}";
            await storage.SaveAsync(storedKey, buffer, renderer.ContentType(export.Format), ct);

            export.Status = ReportExportStatuses.Completed;
            export.CompletedAt = clock.GetUtcNow();
            export.RowCount = table.TotalCount;
            export.FileName = fileName;
            export.StorageKey = storedKey;
            export.ContentType = renderer.ContentType(export.Format);
            export.SizeBytes = buffer.Length;
            export.Error = null;
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ExportFailed(logger, ex, export.ReportExportId, export.ReportKey);
            await transaction.RollbackToSavepointAsync("export", ct);
            if (storedKey is not null) await storage.DeleteAsync(storedKey, CancellationToken.None);
            export.Status = ReportExportStatuses.Failed;
            export.CompletedAt = clock.GetUtcNow();
            export.StorageKey = null;
            export.Error = ex is ReportExportTooLargeException
                ? ex.Message
                : "The export could not be built. Try again or narrow the filters.";
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    [LoggerMessage(EventId = 3200, Level = LogLevel.Error, Message = "Report export {ReportExportId} ({ReportKey}) failed")]
    private static partial void ExportFailed(ILogger logger, Exception exception, Guid reportExportId, string reportKey);
}

public sealed class ReportExportTooLargeException : Exception
{
    public ReportExportTooLargeException()
    {
    }

    public ReportExportTooLargeException(string message) : base(message)
    {
    }

    public ReportExportTooLargeException(string message, Exception innerException) : base(message, innerException)
    {
    }

    public ReportExportTooLargeException(int limit)
        : base(string.Create(CultureInfo.InvariantCulture, $"The report has more than {limit} rows. Narrow the filters and export again."))
    {
    }
}

/// <summary>
/// Worker side of queued exports: opens a scope bound to the export's tenant, shop and requesting user (so query
/// filters and row-level security apply as they would in the API) and builds the file. Re-delivery is harmless:
/// an export that is already completed or failed is skipped.
/// </summary>
public sealed class ReportExportOutboxHandler(IServiceScopeFactory scopes, Notifications.TenantWorkRunner runner) : IOutboxMessageHandler
{
    public string EventType => ReportExportEvents.Requested;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var payload = JsonSerializer.Deserialize<ReportExportRequested>(message.Payload, ReportExportEvents.Json)
            ?? throw new InvalidOperationException("Empty report export payload.");
        var shopId = message.ShopId ?? throw new InvalidOperationException("Report exports need a shop.");
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextInitializer>()
            .Initialize(message.TenantId, payload.RequestedByUserId, shopId);
        await scope.ServiceProvider.GetRequiredService<ReportExportProcessor>().ProcessAsync(payload.ReportExportId, cancellationToken);

        // Tell the requester the file is ready (or why it failed). Idempotent: one notification per export.
        await runner.PublishAsync(message.TenantId, shopId, async (db, ct) =>
        {
            var export = await db.ReportExports.Where(x => x.ReportExportId == payload.ReportExportId)
                .Select(x => new { x.ReportTitle, x.Format, x.Status, x.RowCount, x.Error }).FirstOrDefaultAsync(ct);
            if (export is null || export.Status is not (ReportExportStatuses.Completed or ReportExportStatuses.Failed)) return [];
            var done = export.Status == ReportExportStatuses.Completed;
            return
            [
                new Vyapar.Application.Notifications.NotificationRequest(
                    shopId,
                    Vyapar.Domain.Entities.Notifications.NotificationCategories.ReportReady,
                    done ? $"{export.ReportTitle} export is ready" : $"{export.ReportTitle} export failed",
                    done ? $"Your {export.Format.ToUpperInvariant()} export ({export.RowCount} rows) can be downloaded from My exports." : $"The export could not be built: {export.Error}",
                    "/reports/exports",
                    $"report-export:{payload.ReportExportId:N}",
                    [],
                    [payload.RequestedByUserId],
                    Template: Notifications.NotificationText.Template(done ? Notifications.NotificationTemplateKeys.ReportReady : Notifications.NotificationTemplateKeys.ReportFailed,
                        ("report", export.ReportTitle), ("format", export.Format.ToUpperInvariant()),
                        ("rows", export.RowCount?.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("error", export.Error))),
            ];
        }, cancellationToken);
    }
}
