using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Vyapar.Application.Reports;
using Vyapar.Domain.Entities.Billing;

namespace Vyapar.Infrastructure.Reporting;

/// <summary>
/// Sales come from issued invoices only (orders are not sales; cancelled invoices are excluded). Period figures use
/// invoice totals; product, SKU, category and customer figures use invoice lines, so they exclude invoice-level
/// charges and round-off. Each invoice line is counted once, so partially fulfilled orders invoiced in parts are
/// never double counted.
/// </summary>
public sealed partial class ReportEngine
{
    public const string LineNote = "Line totals exclude invoice-level charges and round-off.";

    public sealed class PeriodSalesRow
    {
        public DateOnly PeriodStart { get; init; }
        public string Period { get; init; } = string.Empty;
        public int Invoices { get; init; }
        public decimal Quantity { get; init; }
        public decimal Gross { get; init; }
        public decimal Discount { get; init; }
        public decimal Taxable { get; init; }
        public decimal Cgst { get; init; }
        public decimal Sgst { get; init; }
        public decimal Igst { get; init; }
        public decimal Gst { get; init; }
        public decimal Adjustments { get; init; }
        public decimal Total { get; init; }
    }

    public sealed class LineSalesRow
    {
        public Guid? ProductId { get; init; }
        public string? ProductName { get; init; }
        public Guid? ProductSkuId { get; init; }
        public string? SkuCode { get; init; }
        public string? Variant { get; init; }
        public string? Packaging { get; init; }
        public string? UnitName { get; init; }
        public Guid? CategoryId { get; init; }
        public string? CategoryName { get; init; }
        public Guid? CustomerId { get; init; }
        public string? CustomerName { get; init; }
        public Guid? CustomerTypeId { get; init; }
        public string? CustomerType { get; init; }
        public int Invoices { get; init; }
        public decimal Quantity { get; init; }
        public decimal Discount { get; init; }
        public decimal Taxable { get; init; }
        public decimal Gst { get; init; }
        public decimal Total { get; init; }
    }

    public sealed class PaymentMethodRow
    {
        public string MethodCode { get; init; } = string.Empty;
        public string MethodName { get; init; } = string.Empty;
        public int Payments { get; init; }
        public decimal Amount { get; init; }
        public decimal Allocated { get; init; }
        public decimal Unallocated { get; init; }
    }

    private static ReportColumn[] LineMoney() =>
        [Count("invoices", "Invoices", total: false), Qty("quantity", "Quantity"), Money("discount", "Discount"),
         Money("taxable", "Taxable amount"), Money("gst", "GST"), Money("total", "Final amount")];

    private void RegisterSales()
    {
        string[] lineFilters = [F.Dates, F.Customer, F.CustomerType, F.Product, F.Sku, F.Category];
        Add("sales.period", ReportAreas.Sales, "Sales by period",
            "Issued invoices per day, week, month or year: quantity, discount, taxable value, GST and invoice total.",
            [F.Dates, F.Customer, F.CustomerType, F.GroupBy], ReportDefaultRanges.Month, "periodStart", false,
            Line("period", "total"),
            [Date("periodStart", "Period start"), Text("period", "Period", sortable: false), Count("invoices", "Invoices"),
             Qty("quantity", "Quantity"), Money("gross", "Gross"), Money("discount", "Discount"), Money("taxable", "Taxable amount"),
             Money("cgst", "CGST"), Money("sgst", "SGST"), Money("igst", "IGST"), Money("gst", "GST"),
             Money("adjustments", "Charges & round-off"), Money("total", "Final amount")],
            async (info, q, ct) => InMemory(info, q, await SalesByPeriodAsync(q, ct)));

        Add("sales.product", ReportAreas.Sales, "Sales by product", "Invoiced quantity and value per product.",
            lineFilters, ReportDefaultRanges.Month, "total", true, Bar("productName", "total"),
            [Text("productName", "Product"), Text("categoryName", "Category"), .. LineMoney()],
            (info, q, ct) => Table(info, q, SalesByProduct(q), ct), LineNote);

        Add("sales.sku", ReportAreas.Sales, "Sales by SKU / variant", "Invoiced quantity and value per SKU (variant and packing).",
            lineFilters, ReportDefaultRanges.Month, "total", true, Bar("skuCode", "total"),
            [Text("skuCode", "SKU"), Text("productName", "Product"), Text("variant", "Variant"), Text("packaging", "Packing"),
             Text("unitName", "Unit"), .. LineMoney()],
            (info, q, ct) => Table(info, q, SalesBySku(q), ct), LineNote);

        Add("sales.category", ReportAreas.Sales, "Sales by category", "Invoiced quantity and value per product category.",
            lineFilters, ReportDefaultRanges.Month, "total", true, Pie("categoryName", "total"),
            [Text("categoryName", "Category"), .. LineMoney()],
            (info, q, ct) => Table(info, q, SalesByCategory(q), ct), LineNote);

        Add("sales.customer", ReportAreas.Sales, "Sales by customer", "Invoiced quantity and value per customer.",
            lineFilters, ReportDefaultRanges.Month, "total", true, Bar("customerName", "total"),
            [Text("customerName", "Customer"), Text("customerType", "Customer type"), .. LineMoney()],
            (info, q, ct) => Table(info, q, SalesByCustomer(q), ct), LineNote);

        Add("sales.customer_type", ReportAreas.Sales, "Sales by customer type", "Invoiced quantity and value per customer type.",
            lineFilters, ReportDefaultRanges.Month, "total", true, Pie("customerType", "total"),
            [Text("customerType", "Customer type"), .. LineMoney()],
            (info, q, ct) => Table(info, q, SalesByCustomerType(q), ct), LineNote);

        Add("sales.payment_method", ReportAreas.Sales, "Sales by payment method",
            "Money received per payment method, from recorded payments (reversed payments excluded).",
            [F.Dates, F.Customer], ReportDefaultRanges.Month, "amount", true, Pie("methodName", "amount"),
            PaymentMethodColumns(), (info, q, ct) => Table(info, q, PaymentsByMethod(q), ct),
            "Customer credit is a settlement from return credit, not money received.");
    }

    private static ReportColumn[] PaymentMethodColumns() =>
        [Text("methodName", "Method"), Count("payments", "Payments"), Money("amount", "Amount received"),
         Money("allocated", "Allocated to invoices"), Money("unallocated", "Advance (unallocated)")];

    private async Task<List<PeriodSalesRow>> SalesByPeriodAsync(ReportQuery q, CancellationToken ct)
    {
        // Daily aggregates in SQL; weeks, months and years are rolled up from those few rows.
        var days = await IssuedInvoices(q).GroupBy(x => x.InvoiceDate).Select(g => new
        {
            Day = g.Key,
            Invoices = g.Count(),
            Gross = g.Sum(x => x.Subtotal),
            Discount = g.Sum(x => x.DiscountAmount),
            Taxable = g.Sum(x => x.TaxableAmount),
            Cgst = g.Sum(x => x.CgstAmount),
            Sgst = g.Sum(x => x.SgstAmount),
            Igst = g.Sum(x => x.IgstAmount),
            Gst = g.Sum(x => x.TaxAmount),
            Adjustments = g.Sum(x => x.AdjustmentAmount),
            Total = g.Sum(x => x.GrandTotal),
        }).ToListAsync(ct);
        var quantities = await SoldLines(q).GroupBy(x => x.Invoice.InvoiceDate)
            .Select(g => new { Day = g.Key, Quantity = g.Sum(x => x.Item.Quantity) })
            .ToDictionaryAsync(x => x.Day, x => x.Quantity, ct);
        var grouping = q.GroupBy is "week" or "month" or "year" ? q.GroupBy : "day";
        return days.GroupBy(x => PeriodStart(x.Day, grouping)).Select(g => new PeriodSalesRow
        {
            PeriodStart = g.Key,
            Period = PeriodLabel(g.Key, grouping),
            Invoices = g.Sum(x => x.Invoices),
            Quantity = g.Sum(x => quantities.GetValueOrDefault(x.Day)),
            Gross = g.Sum(x => x.Gross),
            Discount = g.Sum(x => x.Discount),
            Taxable = g.Sum(x => x.Taxable),
            Cgst = g.Sum(x => x.Cgst),
            Sgst = g.Sum(x => x.Sgst),
            Igst = g.Sum(x => x.Igst),
            Gst = g.Sum(x => x.Gst),
            Adjustments = g.Sum(x => x.Adjustments),
            Total = g.Sum(x => x.Total),
        }).ToList();
    }

    /// <summary>First day of the period containing <paramref name="day"/>; weeks start on Monday (ISO).</summary>
    public static DateOnly PeriodStart(DateOnly day, string grouping) => grouping switch
    {
        "week" => day.AddDays(-(((int)day.DayOfWeek + 6) % 7)),
        "month" => new DateOnly(day.Year, day.Month, 1),
        "year" => new DateOnly(day.Year, 1, 1),
        _ => day,
    };

    public static string PeriodLabel(DateOnly start, string grouping) => grouping switch
    {
        "week" => $"Week of {start.ToString("dd MMM yyyy", CultureInfo.InvariantCulture)}",
        "month" => start.ToString("MMM yyyy", CultureInfo.InvariantCulture),
        "year" => start.Year.ToString(CultureInfo.InvariantCulture),
        _ => start.ToString("dd MMM yyyy", CultureInfo.InvariantCulture),
    };

    private IQueryable<LineSalesRow> SalesByProduct(ReportQuery q) =>
        from line in SoldLines(q)
        join product in db.Products.IgnoreQueryFilters() on line.Item.ProductId equals product.ProductId
        join category in db.ProductCategories.IgnoreQueryFilters() on product.ProductCategoryId equals category.ProductCategoryId
        group new { line.Item, product, category } by new { product.ProductId, product.ProductName, category.CategoryName } into g
        select new LineSalesRow
        {
            ProductId = g.Key.ProductId,
            ProductName = g.Key.ProductName,
            CategoryName = g.Key.CategoryName,
            Invoices = g.Select(x => x.Item.InvoiceId).Distinct().Count(),
            Quantity = g.Sum(x => x.Item.Quantity),
            Discount = g.Sum(x => x.Item.DiscountAmount),
            Taxable = g.Sum(x => x.Item.TaxableAmount),
            Gst = g.Sum(x => x.Item.TaxAmount),
            Total = g.Sum(x => x.Item.FinalLineAmount),
        };

    private IQueryable<LineSalesRow> SalesBySku(ReportQuery q) =>
        from line in SoldLines(q)
        group line.Item by new { line.Item.ProductSkuId, line.Item.ProductId } into g
        select new LineSalesRow
        {
            ProductSkuId = g.Key.ProductSkuId,
            ProductId = g.Key.ProductId,
            SkuCode = g.Max(x => x.SkuCodeSnapshot),
            ProductName = g.Max(x => x.ProductNameSnapshot),
            Variant = g.Max(x => x.VariantSnapshot),
            Packaging = g.Max(x => x.PackagingSnapshot),
            UnitName = g.Max(x => x.UnitNameSnapshot),
            Invoices = g.Select(x => x.InvoiceId).Distinct().Count(),
            Quantity = g.Sum(x => x.Quantity),
            Discount = g.Sum(x => x.DiscountAmount),
            Taxable = g.Sum(x => x.TaxableAmount),
            Gst = g.Sum(x => x.TaxAmount),
            Total = g.Sum(x => x.FinalLineAmount),
        };

    private IQueryable<LineSalesRow> SalesByCategory(ReportQuery q) =>
        from line in SoldLines(q)
        join product in db.Products.IgnoreQueryFilters() on line.Item.ProductId equals product.ProductId
        join category in db.ProductCategories.IgnoreQueryFilters() on product.ProductCategoryId equals category.ProductCategoryId
        group new { line.Item, category } by new { category.ProductCategoryId, category.CategoryName } into g
        select new LineSalesRow
        {
            CategoryId = g.Key.ProductCategoryId,
            CategoryName = g.Key.CategoryName,
            Invoices = g.Select(x => x.Item.InvoiceId).Distinct().Count(),
            Quantity = g.Sum(x => x.Item.Quantity),
            Discount = g.Sum(x => x.Item.DiscountAmount),
            Taxable = g.Sum(x => x.Item.TaxableAmount),
            Gst = g.Sum(x => x.Item.TaxAmount),
            Total = g.Sum(x => x.Item.FinalLineAmount),
        };

    private IQueryable<LineSalesRow> SalesByCustomer(ReportQuery q) =>
        from line in SoldLines(q)
        join customer in db.Customers.IgnoreQueryFilters() on line.Invoice.CustomerId equals customer.CustomerId
        join type in db.CustomerTypes.IgnoreQueryFilters() on customer.CustomerTypeId equals type.CustomerTypeId
        group new { line.Item, customer, type } by new { customer.CustomerId, customer.CustomerName, type.TypeName } into g
        select new LineSalesRow
        {
            CustomerId = g.Key.CustomerId,
            CustomerName = g.Key.CustomerName,
            CustomerType = g.Key.TypeName,
            Invoices = g.Select(x => x.Item.InvoiceId).Distinct().Count(),
            Quantity = g.Sum(x => x.Item.Quantity),
            Discount = g.Sum(x => x.Item.DiscountAmount),
            Taxable = g.Sum(x => x.Item.TaxableAmount),
            Gst = g.Sum(x => x.Item.TaxAmount),
            Total = g.Sum(x => x.Item.FinalLineAmount),
        };

    private IQueryable<LineSalesRow> SalesByCustomerType(ReportQuery q) =>
        from line in SoldLines(q)
        join customer in db.Customers.IgnoreQueryFilters() on line.Invoice.CustomerId equals customer.CustomerId
        join type in db.CustomerTypes.IgnoreQueryFilters() on customer.CustomerTypeId equals type.CustomerTypeId
        group new { line.Item, type } by new { type.CustomerTypeId, type.TypeName } into g
        select new LineSalesRow
        {
            CustomerTypeId = g.Key.CustomerTypeId,
            CustomerType = g.Key.TypeName,
            Invoices = g.Select(x => x.Item.InvoiceId).Distinct().Count(),
            Quantity = g.Sum(x => x.Item.Quantity),
            Discount = g.Sum(x => x.Item.DiscountAmount),
            Taxable = g.Sum(x => x.Item.TaxableAmount),
            Gst = g.Sum(x => x.Item.TaxAmount),
            Total = g.Sum(x => x.Item.FinalLineAmount),
        };

    private IQueryable<PaymentMethodRow> PaymentsByMethod(ReportQuery q) =>
        RecordedPayments(q).GroupBy(x => x.MethodCodeSnapshot).Select(g => new PaymentMethodRow
        {
            MethodCode = g.Key,
            MethodName = g.Max(x => x.MethodNameSnapshot)!,
            Payments = g.Count(),
            Amount = g.Sum(x => x.Amount),
            Allocated = g.Sum(x => x.AllocatedAmount),
            Unallocated = g.Sum(x => x.UnallocatedAmount),
        });
}
