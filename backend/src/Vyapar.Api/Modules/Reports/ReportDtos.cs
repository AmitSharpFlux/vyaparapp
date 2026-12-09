using Vyapar.Application.Reports;

namespace Vyapar.Api.Modules.Reports;

/// <summary>
/// Query string of a report run or export. Dates are the shop's local calendar dates. <see cref="Preset"/> is one of
/// today, yesterday, last_7_days, last_30_days, this_month, previous_month, all or custom (uses From/To). Filters a
/// report does not list in its catalogue entry are ignored.
/// </summary>
public sealed class ReportRequest
{
    public string? Preset { get; init; }
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }

    /// <summary>Another active shop of the business; defaults to the active shop.</summary>
    public Guid? ShopId { get; init; }

    public Guid? CustomerId { get; init; }
    public Guid? CustomerTypeId { get; init; }
    public Guid? ProductId { get; init; }
    public Guid? ProductSkuId { get; init; }
    public Guid? CategoryId { get; init; }
    public Guid? WarehouseId { get; init; }
    public string? Status { get; init; }

    /// <summary>day, week, month or year (period reports).</summary>
    public string? GroupBy { get; init; }

    /// <summary>all, new, active or inactive (customer list).</summary>
    public string? Segment { get; init; }

    public bool? BulkOnly { get; init; }
    public string? Sort { get; init; }
    public bool? Descending { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 50;

    /// <summary>csv, xlsx or pdf (exports only).</summary>
    public string? Format { get; init; }
}

public sealed class DashboardRequest
{
    /// <summary>today, yesterday, last_7_days, last_30_days, this_month (default), previous_month or custom.</summary>
    public string? Preset { get; init; }

    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    public Guid? ShopId { get; init; }
}

public sealed record ReportCatalogueItem(
    string Key,
    string Area,
    string Title,
    string Description,
    IReadOnlyList<string> Filters,
    string DefaultRange,
    IReadOnlyList<ReportColumn> Columns,
    string DefaultSort,
    bool DefaultDescending,
    ReportChart? Chart,
    string? Note,
    bool CanExport);

public sealed record ReportCatalogueResponse(
    Guid ShopId,
    string ShopName,
    bool InventoryEnabled,
    IReadOnlyList<string> Areas,
    IReadOnlyList<ReportCatalogueItem> Reports);

public sealed record ReportExportResponse(
    Guid ReportExportId,
    string ReportKey,
    string ReportTitle,
    string Format,
    string Status,
    DateTimeOffset RequestedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    int? RowCount,
    string? FileName,
    long? SizeBytes,
    string? Error,
    Guid ShopId);

public sealed record DashboardResponse(
    Guid ShopId,
    string ShopName,
    string Preset,
    bool InventoryEnabled,
    bool CanViewReports,
    DashboardData Data);
