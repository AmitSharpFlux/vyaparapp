using System.Text.Json;
using Microsoft.Extensions.Options;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Application.Caching;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Application.Common.Models;
using Vyapar.Application.Inventory;
using Vyapar.Application.Reports;
using Vyapar.Application.Storage;
using Vyapar.Domain.Entities.Inventory;
using Vyapar.Domain.Entities.Reports;
using Vyapar.Domain.Entities.Shops;
using Vyapar.Infrastructure.Reporting;

namespace Vyapar.Api.Modules.Reports;

public sealed class ReportOptions
{
    public const string SectionName = "Reports";

    /// <summary>Exports up to this many rows are built during the request; larger ones are queued for the worker.</summary>
    public int SyncExportRows { get; set; } = 5_000;
}

/// <summary>Validates report requests, enforces permissions and shop scope, and runs, exports and caches reports.</summary>
public sealed class ReportService(
    IReportEngine engine,
    IReportFileRenderer renderer,
    IReportExportStore exports,
    IReportCacheVersion versions,
    ICacheService cache,
    IInventoryRepository shops,
    IFileStorageService storage,
    PermissionGuard guard,
    ITenantContext tenant,
    TimeProvider clock,
    IOptions<ReportOptions> options,
    IOptions<Vyapar.Infrastructure.Configuration.CachingOptions> caching)
{
    private int SyncExportRows => Math.Clamp(options.Value.SyncExportRows, 1, ReportLimits.MaxRows);

    public const int MaxPageSize = 500;

    /// <summary>Dashboard cache lifetime: <c>Caching:Minutes:Dashboard</c> (5 by default).</summary>
    private TimeSpan DashboardCacheLifetime => caching.Value.LifetimeOf("Dashboard", 5);

    private static readonly string[] GroupBys = ["day", "week", "month", "year"];
    private static readonly string[] Segments = ["all", "new", "active", "inactive"];

    private Guid TenantId => tenant.CurrentTenantId ?? throw new PermissionDeniedException("Select a business before performing this action.");
    private Guid UserId => tenant.CurrentUserId ?? throw new PermissionDeniedException("Sign in to perform this action.");

    // ---------- catalogue and runs ----------

    public async Task<ReportCatalogueResponse> CatalogueAsync(Guid? shopId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.ReportsAccess, ct);
        var (shop, settings) = await ShopAsync(shopId, ct);
        var canExport = await guard.HasAsync(PermissionCodes.ReportsExport, ct);
        var items = new List<ReportCatalogueItem>();
        foreach (var info in engine.Definitions)
        {
            if (info.Area == ReportAreas.Inventory && !settings.InventoryEnabled) continue;
            if (!await AllowedAsync(info, ct)) continue;
            items.Add(new ReportCatalogueItem(info.Key, info.Area, info.Title, info.Description, info.Filters, info.DefaultRange,
                info.Columns, info.DefaultSort, info.DefaultDescending, info.Chart, info.Note, canExport));
        }
        var areas = ReportAreas.All.Where(a => items.Any(x => x.Area == a)).ToList();
        return new ReportCatalogueResponse(shop.ShopId, shop.ShopName, settings.InventoryEnabled, areas, items);
    }

    public async Task<ReportTable> RunAsync(string key, ReportRequest request, CancellationToken ct)
    {
        var (_, query, _) = await PrepareAsync(key, request, MaxPageSize, ct);
        return await engine.RunAsync(key, query, ct);
    }

    // ---------- exports ----------

    public sealed record ExportOutcome(byte[]? Content, string? ContentType, string? FileName, ReportExportResponse? Queued);

    public async Task<ExportOutcome> ExportAsync(string key, ReportRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var format = (request.Format ?? string.Empty).Trim().ToLowerInvariant();
        if (!ReportFormats.All.Contains(format))
            throw new RequestValidationException("format", "Use csv, xlsx or pdf.");
        await guard.RequireAsync(PermissionCodes.ReportsExport, ct);
        var (info, query, shop) = await PrepareAsync(key, request, ReportLimits.MaxRows, ct);

        var limit = ReportExportProcessor.RowLimit(format);
        var table = await engine.RunAsync(key, query with { Page = 1, PageSize = SyncExportRows }, ct);
        if (table.TotalCount > limit)
        {
            throw new BusinessRuleViolationException(
                $"This export has {table.TotalCount} rows; {format.ToUpperInvariant()} exports are limited to {limit}. Narrow the filters"
                + (format == ReportFormats.Pdf ? " or export to CSV or Excel." : "."), "export_too_large",
                new { rows = table.TotalCount, limit });
        }

        if (table.TotalCount <= SyncExportRows)
        {
            await using var buffer = new MemoryStream();
            await renderer.RenderAsync(table, format, ReportExportProcessor.Subtitle(shop.ShopName, table), buffer, ct);
            return new ExportOutcome(buffer.ToArray(), renderer.ContentType(format), ReportExportProcessor.FileName(table, format), null);
        }

        var export = new ReportExport
        {
            TenantId = TenantId,
            ShopId = shop.ShopId,
            ReportKey = info.Key,
            ReportTitle = info.Title,
            Format = format,
            ParametersJson = JsonSerializer.Serialize(query with { Page = 1, PageSize = limit }, ReportExportEvents.Json),
            Status = ReportExportStatuses.Queued,
            RequestedByUserId = UserId,
            RequestedAt = clock.GetUtcNow(),
        };
        var message = new OutboxMessage
        {
            TenantId = export.TenantId,
            ShopId = export.ShopId,
            EventType = ReportExportEvents.Requested,
            Payload = JsonSerializer.Serialize(new ReportExportRequested(export.ReportExportId, export.RequestedByUserId), ReportExportEvents.Json),
            OccurredAt = export.RequestedAt,
        };
        await exports.QueueAsync(export, message, ct);
        return new ExportOutcome(null, null, null, Map(export));
    }

    public async Task<PagedResult<ReportExportResponse>> ListExportsAsync(int page, int pageSize, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.ReportsExport, ct);
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var (items, total) = await exports.ListAsync(UserId, page, pageSize, ct);
        return new PagedResult<ReportExportResponse>(items.Select(Map).ToList(), page, pageSize, total);
    }

    public async Task<ReportExportResponse> GetExportAsync(Guid reportExportId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.ReportsExport, ct);
        return Map(await FindExportAsync(reportExportId, ct));
    }

    public async Task<(Stream Content, string ContentType, string FileName)> DownloadAsync(Guid reportExportId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.ReportsExport, ct);
        var export = await FindExportAsync(reportExportId, ct);
        if (export.Status != ReportExportStatuses.Completed || export.StorageKey is null)
            throw new BusinessRuleViolationException("This export is not ready yet.", "export_not_ready", new { status = export.Status });
        var stream = await storage.OpenReadAsync(export.StorageKey, ct)
            ?? throw new ResourceNotFoundException("The export file is no longer available.");
        return (stream, export.ContentType ?? "application/octet-stream", export.FileName ?? "report");
    }

    private async Task<ReportExport> FindExportAsync(Guid reportExportId, CancellationToken ct) =>
        await exports.GetAsync(reportExportId, UserId, ct) ?? throw new ResourceNotFoundException("Export not found.");

    private static ReportExportResponse Map(ReportExport x) =>
        new(x.ReportExportId, x.ReportKey, x.ReportTitle, x.Format, x.Status, x.RequestedAt, x.StartedAt, x.CompletedAt,
            x.RowCount, x.FileName, x.SizeBytes, x.Error, x.ShopId);

    // ---------- dashboard ----------

    public async Task<DashboardResponse> DashboardAsync(DashboardRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.DashboardAccess, ct);
        var (shop, settings) = await ShopAsync(request.ShopId, ct);
        var zone = ReportPeriod.Zone(settings.TimeZone);
        var today = ReportPeriod.TodayIn(zone, clock.GetUtcNow());
        var preset = string.IsNullOrWhiteSpace(request.Preset) && request.From is null && request.To is null ? ReportPeriod.ThisMonth : request.Preset;
        var range = ReportPeriod.Resolve(preset, request.From, request.To, today, ReportDefaultRanges.Month);
        if (range.From is not DateOnly from || range.To is not DateOnly to)
            throw new RequestValidationException("preset", "The dashboard needs a start and an end date.");

        var sections = DashboardSections.Approvals;
        foreach (var (section, permission) in ReportAccess.DashboardSectionPermissions)
            if (await guard.HasAsync(permission, ct)) sections |= section;
        if (!settings.InventoryEnabled) sections &= ~DashboardSections.Inventory;

        var query = new DashboardQuery(TenantId, shop.ShopId, from, to, ReportPeriod.StartOf(from, zone), ReportPeriod.StartOf(to.AddDays(1), zone),
            today, ReportPeriod.StartOf(today, zone), ReportPeriod.StartOf(today.AddDays(1), zone), sections, settings.InventoryEnabled);
        var version = await versions.GetAsync(TenantId, shop.ShopId, ct);
        var cacheKey = DashboardCacheKey(TenantId, shop.ShopId, version, query);
        var useCache = caching.Value.Enabled;
        var data = useCache ? await cache.GetAsync<DashboardData>(cacheKey, ct) : null;
        if (data is null)
        {
            data = await engine.GetDashboardAsync(query, ct);
            if (useCache) await cache.SetAsync(cacheKey, data, DashboardCacheLifetime, ct);
        }
        return new DashboardResponse(shop.ShopId, shop.ShopName, range.Preset, settings.InventoryEnabled,
            await guard.HasAsync(PermissionCodes.ReportsAccess, ct), data);
    }

    /// <summary>Tenant, shop and cache generation lead the key, so entries can never be shared across businesses or shops.</summary>
    public static string DashboardCacheKey(Guid tenantId, Guid shopId, string version, DashboardQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return $"reports:dashboard:{tenantId:N}:{shopId:N}:{version}:{query.From:yyyyMMdd}:{query.To:yyyyMMdd}:{query.Today:yyyyMMdd}:{(int)query.Sections}";
    }

    // ---------- shared ----------

    private async Task<bool> AllowedAsync(ReportDefinitionInfo info, CancellationToken ct)
    {
        foreach (var permission in ReportAccess.Required(info))
            if (!await guard.HasAsync(permission, ct)) return false;
        return true;
    }

    private async Task<(Shop Shop, ShopSetting Settings)> ShopAsync(Guid? shopId, CancellationToken ct)
    {
        var id = shopId ?? tenant.CurrentShopId ?? throw new PermissionDeniedException("Select a shop before performing this action.");
        var shop = await shops.GetShopWithSettingsAsync(id, ct);
        if (shop is null || !shop.IsActive) throw new ResourceNotFoundException("Shop not found.");
        var settings = shop.Setting ?? throw new BusinessRuleViolationException("Configure the shop settings first.", "shop_settings_missing");
        return (shop, settings);
    }

    private async Task<(ReportDefinitionInfo Info, ReportQuery Query, Shop Shop)> PrepareAsync(
        string key, ReportRequest request, int maxPageSize, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var info = engine.Find(key) ?? throw new ResourceNotFoundException("Report not found.");
        await guard.RequireAsync(PermissionCodes.ReportsAccess, ct);
        foreach (var permission in ReportAccess.Required(info)) await guard.RequireAsync(permission, ct);
        var (shop, settings) = await ShopAsync(request.ShopId, ct);
        if (info.Area == ReportAreas.Inventory && !settings.InventoryEnabled)
            throw new BusinessRuleViolationException("Inventory management is not enabled for this shop.", "inventory_disabled");

        bool Has(string filter) => info.Filters.Contains(filter);
        var zone = ReportPeriod.Zone(settings.TimeZone);
        var today = ReportPeriod.TodayIn(zone, clock.GetUtcNow());
        var range = Has("dates")
            ? ReportPeriod.Resolve(request.Preset, request.From, request.To, today, info.DefaultRange)
            : new ReportPeriod.Range(ReportPeriod.All, null, null);

        var errors = new Dictionary<string, string[]>();
        var groupBy = request.GroupBy?.Trim().ToLowerInvariant();
        if (Has("groupBy") && groupBy is not null && !GroupBys.Contains(groupBy)) errors["groupBy"] = ["Use day, week, month or year."];
        var segment = request.Segment?.Trim().ToLowerInvariant();
        if (Has("segment") && segment is not null && !Segments.Contains(segment)) errors["segment"] = ["Use all, new, active or inactive."];
        var status = request.Status?.Trim().ToLowerInvariant();
        if (status is { Length: > 50 }) errors["status"] = ["The status is too long."];
        if (request.Page < 1) errors["page"] = ["The page must be 1 or more."];
        if (request.PageSize < 1 || request.PageSize > maxPageSize) errors["pageSize"] = [$"The page size must be between 1 and {maxPageSize}."];
        if (info.Key == "customers.purchase_history" && request.CustomerId is null) errors["customerId"] = ["Choose a customer."];
        if (request.Sort is { Length: > 60 }) errors["sort"] = ["Unknown sort column."];
        if (errors.Count > 0) throw new RequestValidationException(errors);

        var query = new ReportQuery
        {
            TenantId = TenantId,
            ShopId = shop.ShopId,
            Today = today,
            From = range.From,
            To = range.To,
            FromUtc = range.From is DateOnly f ? ReportPeriod.StartOf(f, zone) : null,
            ToUtc = range.To is DateOnly t ? ReportPeriod.StartOf(t.AddDays(1), zone) : null,
            CustomerId = Has("customerId") ? request.CustomerId : null,
            CustomerTypeId = Has("customerTypeId") ? request.CustomerTypeId : null,
            ProductId = Has("productId") ? request.ProductId : null,
            ProductSkuId = Has("productSkuId") ? request.ProductSkuId : null,
            CategoryId = Has("categoryId") ? request.CategoryId : null,
            WarehouseId = Has("warehouseId") ? request.WarehouseId : null,
            Status = Has("status") && !string.IsNullOrEmpty(status) ? status : null,
            GroupBy = Has("groupBy") ? groupBy : null,
            Segment = Has("segment") ? segment : null,
            BulkOnly = Has("bulkOnly") ? request.BulkOnly : null,
            ValuationMethod = StockValuationMethods.IsKnown(settings.StockValuationMethod) ? settings.StockValuationMethod : StockValuationMethods.WeightedAverage,
            Sort = request.Sort,
            Descending = request.Descending,
            Page = request.Page,
            PageSize = request.PageSize,
        };
        return (info, query, shop);
    }
}
