namespace Vyapar.Application.Reports;

public static class ReportAreas
{
    public const string Sales = "sales";
    public const string Orders = "orders";
    public const string Payments = "payments";
    public const string Customers = "customers";
    public const string Products = "products";
    public const string Inventory = "inventory";
    public const string Returns = "returns";

    public static readonly IReadOnlyList<string> All = [Sales, Orders, Payments, Customers, Products, Inventory, Returns];
}

/// <summary>How a column is formatted and whether it can be totalled.</summary>
public static class ReportColumnTypes
{
    public const string Text = "text";
    public const string Count = "count";
    public const string Quantity = "quantity";
    public const string Money = "money";
    public const string Date = "date";
    public const string DateTime = "datetime";
    public const string Status = "status";
}

/// <summary>Which dates a report uses when the caller gives none.</summary>
public static class ReportDefaultRanges
{
    /// <summary>The current month (shop time zone).</summary>
    public const string Month = "month";

    /// <summary>No date bound (all history) unless the caller sets one.</summary>
    public const string All = "all";

    /// <summary>A position at a point in time; dates are ignored (e.g. current stock, open invoices).</summary>
    public const string None = "none";
}

public static class ReportFormats
{
    public const string Csv = "csv";
    public const string Xlsx = "xlsx";
    public const string Pdf = "pdf";

    public static readonly IReadOnlyList<string> All = [Csv, Xlsx, Pdf];
}

public static class ReportExportStatuses
{
    public const string Queued = "queued";
    public const string Processing = "processing";
    public const string Completed = "completed";
    public const string Failed = "failed";

    /// <summary>The file was removed by the retention clean-up; request the export again.</summary>
    public const string Expired = "expired";
}

public sealed record ReportColumn(string Key, string Label, string Type, bool Sortable = true, bool Total = false);

public sealed record ReportChart(string Type, string LabelKey, IReadOnlyList<string> ValueKeys);

/// <summary>A report the engine can run. <see cref="Filters"/> lists the query parameters it honours.</summary>
public sealed record ReportDefinitionInfo(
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
    string? Note);

/// <summary>A report request already validated and scoped by the API (tenant, shop and dates resolved).</summary>
public sealed record ReportQuery
{
    public required Guid TenantId { get; init; }
    public required Guid ShopId { get; init; }
    public required DateOnly Today { get; init; }

    /// <summary>Inclusive local dates; null means unbounded.</summary>
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }

    /// <summary>The same range as instants (shop time zone), for timestamp columns. <see cref="ToUtc"/> is exclusive.</summary>
    public DateTimeOffset? FromUtc { get; init; }
    public DateTimeOffset? ToUtc { get; init; }

    public Guid? CustomerId { get; init; }
    public Guid? CustomerTypeId { get; init; }
    public Guid? ProductId { get; init; }
    public Guid? ProductSkuId { get; init; }
    public Guid? CategoryId { get; init; }
    public Guid? WarehouseId { get; init; }
    public string? Status { get; init; }
    public string? GroupBy { get; init; }
    public string? Segment { get; init; }
    public bool? BulkOnly { get; init; }
    public string? ValuationMethod { get; init; }
    public string? Sort { get; init; }
    public bool? Descending { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 50;
}

public sealed record ReportTable(
    string Key,
    string Title,
    string Area,
    DateOnly? From,
    DateOnly? To,
    IReadOnlyList<ReportColumn> Columns,
    IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows,
    IReadOnlyDictionary<string, object?> Totals,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages,
    string Sort,
    bool Descending,
    ReportChart? Chart,
    string? Note);

// ---------- dashboard ----------

/// <summary>Which dashboard sections the caller may see (decided by permissions in the API).</summary>
[Flags]
public enum DashboardSections
{
    None = 0,
    Sales = 1,
    Orders = 2,
    Invoices = 4,
    Payments = 8,
    Customers = 16,
    Returns = 32,
    Inventory = 64,
    Approvals = 128,
}

public sealed record DashboardQuery(
    Guid TenantId,
    Guid ShopId,
    DateOnly From,
    DateOnly To,
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    DateOnly Today,
    DateTimeOffset TodayStartUtc,
    DateTimeOffset TomorrowStartUtc,
    DashboardSections Sections,
    bool InventoryEnabled);

public sealed record DashboardSales(
    decimal TotalSales,
    int InvoiceCount,
    decimal GrossAmount,
    decimal DiscountAmount,
    decimal TaxableAmount,
    decimal GstAmount,
    decimal AdjustmentAmount,
    decimal ReturnsAmount,
    decimal NetSales,
    decimal TodaySales,
    decimal MonthSales);

public sealed record DashboardOrders(
    int TotalOrders,
    int Draft,
    int PendingConfirmation,
    int Confirmed,
    int Processing,
    int ReadyForCollection,
    int Completed,
    int Cancelled,
    decimal OrderValue,
    int BulkOrders,
    decimal PendingBulkQuantity,
    int PendingFulfillments);

public sealed record DashboardInvoices(
    int TotalInvoices,
    int Paid,
    int PartiallyPaid,
    int Unpaid,
    int Overdue,
    int Cancelled,
    decimal OutstandingAmount,
    decimal OverdueAmount,
    int OpenInvoices);

public sealed record DashboardPayments(decimal Received, int PaymentCount, decimal CreditApplied, IReadOnlyList<DashboardPoint> ByMethod);

public sealed record DashboardCustomers(int TotalCustomers, int NewCustomers, int ActiveCustomers);

public sealed record DashboardReturns(int Returns, decimal ReturnValue, int PendingApproval, decimal Refunded, decimal CreditIssued, int CreditNotes);

public sealed record DashboardInventory(int LowStockCount, int StockedSkus, decimal AvailableQuantity, decimal DamagedQuantity, decimal DefectiveQuantity, IReadOnlyList<DashboardLowStock> LowStock);

public sealed record DashboardLowStock(Guid ProductSkuId, string SkuCode, string ProductName, string WarehouseName, decimal Available, decimal Minimum);

public sealed record DashboardApprovals(int OrdersPendingConfirmation, int ReturnsPendingApproval, int AdjustmentsPendingApproval, int BulkAmendmentsPending);

/// <summary>A labelled value for charts (date, status, method, product…).</summary>
public sealed record DashboardPoint(string Key, string Label, decimal Value, int Count);

public sealed record DashboardRecentOrder(Guid OrderId, string OrderNumber, string CustomerName, string Status, bool IsBulkOrder, decimal GrandTotal, DateTimeOffset CreatedAt);

public sealed record DashboardRecentPayment(Guid PaymentId, string PaymentNumber, string CustomerName, string MethodName, decimal Amount, DateOnly PaymentDate);

public sealed record DashboardData(
    DateOnly From,
    DateOnly To,
    DashboardSales? Sales,
    DashboardOrders? Orders,
    DashboardInvoices? Invoices,
    DashboardPayments? Payments,
    DashboardCustomers? Customers,
    DashboardReturns? Returns,
    DashboardInventory? Inventory,
    DashboardApprovals? Approvals,
    IReadOnlyList<DashboardPoint> SalesTrend,
    string SalesTrendGrouping,
    IReadOnlyList<DashboardPoint> OrdersByStatus,
    IReadOnlyList<DashboardPoint> TopProducts,
    IReadOnlyList<DashboardRecentOrder> RecentOrders,
    IReadOnlyList<DashboardRecentPayment> RecentPayments,
    DateTimeOffset GeneratedAt);

// ---------- services ----------

public interface IReportEngine
{
    IReadOnlyList<ReportDefinitionInfo> Definitions { get; }

    ReportDefinitionInfo? Find(string key);

    /// <summary>Runs a report. Sorting, paging and totals happen in the database.</summary>
    Task<ReportTable> RunAsync(string key, ReportQuery query, CancellationToken cancellationToken);

    Task<DashboardData> GetDashboardAsync(DashboardQuery query, CancellationToken cancellationToken);
}

/// <summary>Writes a report table as CSV, Excel or PDF.</summary>
public interface IReportFileRenderer
{
    Task RenderAsync(ReportTable table, string format, string? subtitle, Stream destination, CancellationToken cancellationToken);

    string ContentType(string format);
}

/// <summary>
/// Cache generation per tenant and shop. Cached report data is keyed with the current generation; any change to
/// orders, invoices, payments, returns, customers or stock moves the generation on, so stale entries are never read.
/// </summary>
public interface IReportCacheVersion
{
    Task<string> GetAsync(Guid tenantId, Guid shopId, CancellationToken cancellationToken);

    Task BumpAsync(Guid tenantId, Guid shopId, CancellationToken cancellationToken);
}

/// <summary>Queued report exports of the current tenant. Reads are limited to the requesting user's own exports.</summary>
public interface IReportExportStore
{
    /// <summary>Saves the export row and its outbox message in one transaction.</summary>
    Task QueueAsync(Vyapar.Domain.Entities.Reports.ReportExport reportExport, Vyapar.Domain.Entities.Inventory.OutboxMessage message, CancellationToken cancellationToken);

    Task<Vyapar.Domain.Entities.Reports.ReportExport?> GetAsync(Guid reportExportId, Guid requestedByUserId, CancellationToken cancellationToken);

    Task<(List<Vyapar.Domain.Entities.Reports.ReportExport> Items, int TotalCount)> ListAsync(
        Guid requestedByUserId, int page, int pageSize, CancellationToken cancellationToken);
}
