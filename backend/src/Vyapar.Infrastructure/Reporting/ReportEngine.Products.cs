using Microsoft.EntityFrameworkCore;
using Vyapar.Application.Reports;
using Vyapar.Domain.Entities.Billing;

namespace Vyapar.Infrastructure.Reporting;

/// <summary>Product performance from issued invoice lines; price history from the shop's price-list audit trail.</summary>
public sealed partial class ReportEngine
{
    public sealed class ProductMovementRow
    {
        public Guid ProductId { get; init; }
        public string ProductName { get; init; } = string.Empty;
        public string ProductCode { get; init; } = string.Empty;
        public string CategoryName { get; init; } = string.Empty;
        public decimal Quantity { get; init; }
        public int Invoices { get; init; }
        public decimal Total { get; init; }
    }

    public sealed class PriceHistoryRow
    {
        public Guid SkuPriceHistoryId { get; init; }
        public DateTimeOffset ChangedAt { get; init; }
        public DateOnly EffectiveFrom { get; init; }
        public string PriceListName { get; init; } = string.Empty;
        public string SkuCode { get; init; } = string.Empty;
        public string ProductName { get; init; } = string.Empty;
        public string ChangeType { get; init; } = string.Empty;
        public string ChangeSource { get; init; } = string.Empty;
        public decimal? PreviousPrice { get; init; }
        public decimal? NewPrice { get; init; }
        public string Reason { get; init; } = string.Empty;
        public string? ChangedBy { get; init; }
    }

    private void RegisterProducts()
    {
        string[] lineFilters = [F.Dates, F.Customer, F.CustomerType, F.Product, F.Sku, F.Category];
        Add("products.best_sellers", ReportAreas.Products, "Best-selling products", "Products ranked by quantity invoiced.",
            lineFilters, ReportDefaultRanges.Month, "quantity", true, Bar("productName", "quantity"),
            [Text("productName", "Product"), Text("categoryName", "Category"), .. LineMoney()],
            (info, q, ct) => Table(info, q, SalesByProduct(q), ct), LineNote);

        Add("products.best_skus", ReportAreas.Products, "Best-selling SKUs", "SKUs ranked by quantity invoiced.",
            lineFilters, ReportDefaultRanges.Month, "quantity", true, Bar("skuCode", "quantity"),
            [Text("skuCode", "SKU"), Text("productName", "Product"), Text("variant", "Variant"), Text("packaging", "Packing"),
             Text("unitName", "Unit"), .. LineMoney()],
            (info, q, ct) => Table(info, q, SalesBySku(q), ct), LineNote);

        Add("products.low_sellers", ReportAreas.Products, "Low-selling products",
            "Active products ranked from the lowest quantity invoiced, including products with no sales in the period.",
            [F.Dates, F.Category], ReportDefaultRanges.Month, "quantity", false, null,
            [Text("productName", "Product"), Text("productCode", "Code"), Text("categoryName", "Category"),
             Qty("quantity", "Quantity"), Count("invoices", "Invoices", total: false), Money("total", "Final amount")],
            (info, q, ct) => Table(info, q, LowSellers(q), ct));

        Add("products.quantity", ReportAreas.Products, "Product-wise sales quantity", "Quantity and value invoiced per product.",
            lineFilters, ReportDefaultRanges.Month, "productName", false, Bar("productName", "quantity"),
            [Text("productName", "Product"), Text("categoryName", "Category"), .. LineMoney()],
            (info, q, ct) => Table(info, q, SalesByProduct(q), ct), LineNote);

        Add("products.category", ReportAreas.Products, "Category-wise sales", "Quantity and value invoiced per category.",
            lineFilters, ReportDefaultRanges.Month, "total", true, Pie("categoryName", "total"),
            [Text("categoryName", "Category"), .. LineMoney()],
            (info, q, ct) => Table(info, q, SalesByCategory(q), ct), LineNote);

        Add("products.price_history", ReportAreas.Products, "Product price history",
            "Selling-price changes on the shop's price lists in the period, with old and new price and reason.",
            [F.Dates, F.Product, F.Sku], ReportDefaultRanges.Month, "changedAt", true, null,
            [Stamp("changedAt", "Changed"), Date("effectiveFrom", "Effective"), Text("priceListName", "Price list"),
             Text("skuCode", "SKU"), Text("productName", "Product"), Status("changeType", "Change"), Status("changeSource", "Source"),
             Money("previousPrice", "Old price", total: false), Money("newPrice", "New price", total: false),
             Text("reason", "Reason"), Text("changedBy", "Changed by")],
            (info, q, ct) => Table(info, q, PriceHistory(q), ct));
    }

    private IQueryable<ProductMovementRow> LowSellers(ReportQuery q)
    {
        var lines = SoldLines(q with { CategoryId = null });
        var products =
            from product in db.Products.IgnoreQueryFilters()
            where product.TenantId == q.TenantId && product.IsActive
            join category in db.ProductCategories.IgnoreQueryFilters() on product.ProductCategoryId equals category.ProductCategoryId
            select new { product, category };
        if (q.CategoryId is Guid categoryId) products = products.Where(x => x.product.ProductCategoryId == categoryId);
        return products.Select(x => new ProductMovementRow
        {
            ProductId = x.product.ProductId,
            ProductName = x.product.ProductName,
            ProductCode = x.product.ProductCode,
            CategoryName = x.category.CategoryName,
            Quantity = lines.Where(l => l.Item.ProductId == x.product.ProductId).Sum(l => (decimal?)l.Item.Quantity) ?? 0,
            Invoices = lines.Where(l => l.Item.ProductId == x.product.ProductId).Select(l => l.Item.InvoiceId).Distinct().Count(),
            Total = lines.Where(l => l.Item.ProductId == x.product.ProductId).Sum(l => (decimal?)l.Item.FinalLineAmount) ?? 0,
        });
    }

    private IQueryable<PriceHistoryRow> PriceHistory(ReportQuery q)
    {
        var history =
            from change in db.SkuPriceHistory.IgnoreQueryFilters()
            where change.TenantId == q.TenantId
            join list in db.PriceLists.IgnoreQueryFilters() on change.PriceListId equals list.PriceListId
            where list.ShopId == q.ShopId
            join sku in db.ProductSkus.IgnoreQueryFilters() on change.ProductSkuId equals sku.ProductSkuId
            join product in db.Products.IgnoreQueryFilters() on sku.ProductId equals product.ProductId
            select new { change, list, sku, product };
        if (q.FromUtc is DateTimeOffset from) history = history.Where(x => x.change.ChangedAt >= from);
        if (q.ToUtc is DateTimeOffset to) history = history.Where(x => x.change.ChangedAt < to);
        if (q.ProductId is Guid productId) history = history.Where(x => x.product.ProductId == productId);
        if (q.ProductSkuId is Guid skuId) history = history.Where(x => x.sku.ProductSkuId == skuId);
        return history.Select(x => new PriceHistoryRow
        {
            SkuPriceHistoryId = x.change.SkuPriceHistoryId,
            ChangedAt = x.change.ChangedAt,
            EffectiveFrom = x.change.EffectiveFrom,
            PriceListName = x.list.PriceListName,
            SkuCode = x.sku.SkuCode,
            ProductName = x.product.ProductName,
            ChangeType = x.change.ChangeType,
            ChangeSource = x.change.ChangeSource,
            PreviousPrice = x.change.PreviousPrice,
            NewPrice = x.change.NewPrice,
            Reason = x.change.Reason,
            ChangedBy = x.change.ChangedByUserId == null ? null : db.Users.IgnoreQueryFilters().Where(un => un.UserId == x.change.ChangedByUserId.Value).Select(un => un.FullName).FirstOrDefault(),
        });
    }
}
