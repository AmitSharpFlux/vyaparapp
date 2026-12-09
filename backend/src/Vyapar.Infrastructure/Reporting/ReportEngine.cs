using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Vyapar.Application.Reports;
using Vyapar.Infrastructure.Persistence;

namespace Vyapar.Infrastructure.Reporting;

/// <summary>
/// Read-only reporting over the transactional tables. Every query names the tenant and shop explicitly (query filters
/// are bypassed so a report can target any shop of the business the API has validated); PostgreSQL row-level
/// security still confines the connection to the current tenant. Grouping, sorting, paging and totals run in SQL.
/// </summary>
public sealed partial class ReportEngine : IReportEngine
{
    private readonly VyaparDbContext db;
    private readonly Dictionary<string, Definition> definitions = new(StringComparer.Ordinal);

    public ReportEngine(VyaparDbContext db)
    {
        this.db = db;
        RegisterSales();
        RegisterOrders();
        RegisterPayments();
        RegisterCustomers();
        RegisterProducts();
        RegisterInventory();
        RegisterReturns();
    }

    public IReadOnlyList<ReportDefinitionInfo> Definitions => definitions.Values.Select(x => x.Info).ToList();

    public ReportDefinitionInfo? Find(string key) => definitions.GetValueOrDefault(key)?.Info;

    public Task<ReportTable> RunAsync(string key, ReportQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var definition = definitions.GetValueOrDefault(key) ?? throw new KeyNotFoundException($"Unknown report '{key}'.");
        return definition.Run(definition.Info, query, cancellationToken);
    }

    // ---------- registration ----------

    private sealed record Definition(ReportDefinitionInfo Info, Func<ReportDefinitionInfo, ReportQuery, CancellationToken, Task<ReportTable>> Run);

    private static class F
    {
        public const string Dates = "dates";
        public const string Customer = "customerId";
        public const string CustomerType = "customerTypeId";
        public const string Product = "productId";
        public const string Sku = "productSkuId";
        public const string Category = "categoryId";
        public const string Warehouse = "warehouseId";
        public const string Status = "status";
        public const string GroupBy = "groupBy";
        public const string Segment = "segment";
        public const string Bulk = "bulkOnly";
    }

    private void Add(
        string key, string area, string title, string description, string[] filters, string range,
        string sort, bool descending, ReportChart? chart, ReportColumn[] columns,
        Func<ReportDefinitionInfo, ReportQuery, CancellationToken, Task<ReportTable>> run, string? note = null) =>
        definitions.Add(key, new Definition(
            new ReportDefinitionInfo(key, area, title, description, filters, range, columns, sort, descending, chart, note), run));

    private static ReportColumn Text(string key, string label, bool sortable = true) => new(key, label, ReportColumnTypes.Text, sortable);
    private static ReportColumn Status(string key, string label) => new(key, label, ReportColumnTypes.Status);
    private static ReportColumn Date(string key, string label) => new(key, label, ReportColumnTypes.Date);
    private static ReportColumn Stamp(string key, string label) => new(key, label, ReportColumnTypes.DateTime);
    private static ReportColumn Count(string key, string label, bool total = true) => new(key, label, ReportColumnTypes.Count, true, total);
    private static ReportColumn Qty(string key, string label, bool total = true) => new(key, label, ReportColumnTypes.Quantity, true, total);
    private static ReportColumn Money(string key, string label, bool total = true) => new(key, label, ReportColumnTypes.Money, true, total);
    private static ReportChart Bar(string label, params string[] values) => new("bar", label, values);
    private static ReportChart Line(string label, params string[] values) => new("line", label, values);
    private static ReportChart Pie(string label, string value) => new("pie", label, [value]);

    // ---------- generic table ----------

    /// <summary>Sorts (whitelisted columns only), pages and totals a projected query in the database.</summary>
    private static async Task<ReportTable> Table<T>(ReportDefinitionInfo info, ReportQuery q, IQueryable<T> query, CancellationToken ct)
    {
        var (sort, descending) = ResolveSort(info, q);
        var total = await query.CountAsync(ct);
        var page = Math.Max(1, q.Page);
        var size = Math.Clamp(q.PageSize, 1, ReportLimits.MaxRows);
        var ordered = OrderBy(query, Property<T>(sort), descending);
        var first = info.Columns[0].Key;
        if (first != sort && Property<T>(first) is { } tie) ordered = ThenBy(ordered, tie);
        var rows = await ordered.Skip((page - 1) * size).Take(size).ToListAsync(ct);

        var totals = new Dictionary<string, object?>();
        foreach (var column in info.Columns.Where(x => x.Total))
        {
            var property = Property<T>(column.Key)!;
            totals[column.Key] = total <= rows.Count && page == 1
                ? rows.Sum(x => Convert.ToDecimal(property.GetValue(x), CultureInfo.InvariantCulture))
                : await SumAsync(query, property, ct);
        }
        return Build(info, q, rows.Select(Row).ToList(), totals, page, size, total, sort, descending);
    }

    /// <summary>For reports computed in memory from already-aggregated data (small row counts).</summary>
    private static ReportTable InMemory<T>(ReportDefinitionInfo info, ReportQuery q, IEnumerable<T> source)
    {
        var (sort, descending) = ResolveSort(info, q);
        var all = source.ToList();
        var property = Property<T>(sort)!;
        var sorted = (descending ? all.OrderByDescending(x => property.GetValue(x)) : all.OrderBy(x => property.GetValue(x))).ToList();
        var page = Math.Max(1, q.Page);
        var size = Math.Clamp(q.PageSize, 1, ReportLimits.MaxRows);
        var totals = info.Columns.Where(x => x.Total).ToDictionary(
            x => x.Key,
            x => (object?)all.Sum(r => Convert.ToDecimal(Property<T>(x.Key)!.GetValue(r), CultureInfo.InvariantCulture)));
        return Build(info, q, sorted.Skip((page - 1) * size).Take(size).Select(Row).ToList(), totals, page, size, all.Count, sort, descending);
    }

    private static ReportTable Build(
        ReportDefinitionInfo info, ReportQuery q, IReadOnlyList<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyDictionary<string, object?> totals, int page, int size, int total, string sort, bool descending) =>
        new(info.Key, info.Title, info.Area,
            info.DefaultRange == ReportDefaultRanges.None ? null : q.From,
            info.DefaultRange == ReportDefaultRanges.None ? null : q.To,
            info.Columns, rows, totals, page, size, total, (int)Math.Ceiling(total / (double)size), sort, descending, info.Chart, info.Note);

    private static (string Sort, bool Descending) ResolveSort(ReportDefinitionInfo info, ReportQuery q)
    {
        var requested = info.Columns.FirstOrDefault(x => x.Sortable && string.Equals(x.Key, q.Sort, StringComparison.OrdinalIgnoreCase));
        return requested is null ? (info.DefaultSort, info.DefaultDescending) : (requested.Key, q.Descending ?? false);
    }

    private static Dictionary<string, object?> Row<T>(T row)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var property in RowProperties<T>.All)
            values[JsonName(property.Name)] = property.GetValue(row);
        return values;
    }

    private static string JsonName(string name) => char.ToLowerInvariant(name[0]) + name[1..];

    private static PropertyInfo? Property<T>(string key) =>
        RowProperties<T>.All.FirstOrDefault(x => string.Equals(x.Name, key, StringComparison.OrdinalIgnoreCase));

    private static class RowProperties<T>
    {
        public static readonly PropertyInfo[] All = typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance);
    }

    private static IOrderedQueryable<T> OrderBy<T>(IQueryable<T> query, PropertyInfo? property, bool descending) =>
        property is null ? query.OrderBy(_ => 0) : Apply(query, property, descending ? "OrderByDescending" : "OrderBy");

    private static IOrderedQueryable<T> ThenBy<T>(IOrderedQueryable<T> query, PropertyInfo property) => Apply(query, property, "ThenBy");

    private static IOrderedQueryable<T> Apply<T>(IQueryable<T> query, PropertyInfo property, string method)
    {
        var parameter = Expression.Parameter(typeof(T), "x");
        var lambda = Expression.Lambda(Expression.Property(parameter, property), parameter);
        var call = Expression.Call(typeof(Queryable), method, [typeof(T), property.PropertyType], query.Expression, Expression.Quote(lambda));
        return (IOrderedQueryable<T>)query.Provider.CreateQuery<T>(call);
    }

    private static async Task<decimal> SumAsync<T>(IQueryable<T> query, PropertyInfo property, CancellationToken ct)
    {
        var parameter = Expression.Parameter(typeof(T), "x");
        var body = Expression.Convert(Expression.Property(parameter, property), typeof(decimal?));
        var selector = Expression.Lambda<Func<T, decimal?>>(body, parameter);
        return await query.SumAsync(selector, ct) ?? 0;
    }
}

public static class ReportLimits
{
    /// <summary>Largest page (and the most rows any single run or export returns).</summary>
    public const int MaxRows = 100_000;
}
