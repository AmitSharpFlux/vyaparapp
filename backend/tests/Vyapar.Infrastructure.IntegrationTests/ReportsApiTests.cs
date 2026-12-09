#pragma warning disable CA1861 // inline request payloads in tests
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Vyapar.Api.Modules.Reports;
using Vyapar.Application.Reports;
using Vyapar.Infrastructure.Outbox;
using Vyapar.Infrastructure.Persistence;
using Vyapar.Infrastructure.Persistence.Repositories.Inventory;
using Vyapar.Infrastructure.Reporting;
using static Vyapar.Infrastructure.IntegrationTests.ApiJson;

namespace Vyapar.Infrastructure.IntegrationTests;

/// <summary>
/// Dashboard and business reports. Prices: Report Rice 1 kg at 100.00 + 5% GST (exclusive), so one unit is 105.00.
/// The shop runs on Asia/Kolkata time; "today" below is the shop's date.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class ReportsApiTests(ApiTestFixture fixture)
{
    private static readonly Guid Kg = Guid.Parse("00000000-0000-0000-0000-000000003001");
    private static readonly Guid Packet = Guid.Parse("00000000-0000-0000-0000-000000003008");
    private static readonly Guid RetailType = Guid.Parse("00000000-0000-0000-0000-000000002001");

    [Fact]
    public async Task DashboardAndReportsCountIssuedInvoicesAndRecordedPaymentsOnce()
    {
        var s = await SetupAsync("rep-main");
        using var client = fixture.Client(s.Owner.Token);
        var cash = await MethodAsync(client, "cash");
        var upi = await MethodAsync(client, "upi");

        // A: 3 units paid in full by cash. B: 2 units, 100.00 by UPI. C: a cancelled draft order. D: an invoice that is cancelled.
        var (invoiceA, lineA, _) = await InvoiceAsync(client, s, 3);
        var (invoiceB, _, _) = await InvoiceAsync(client, s, 2);
        var orderC = await DraftAsync(client, s, 4);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{orderC}/cancel", new { reason = "Customer left" }), HttpStatusCode.OK);
        var (invoiceD, _, _) = await InvoiceAsync(client, s, 1);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/invoices/{invoiceD}/cancel", new { reason = "Wrong customer" }), HttpStatusCode.OK);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/invoices/{invoiceA}/payments", new { paymentMethodId = cash, amount = 315m }), HttpStatusCode.Created);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/invoices/{invoiceB}/payments", new { paymentMethodId = upi, amount = 100m, referenceNumber = "UPI-REP-1" }), HttpStatusCode.Created);

        var dashboard = await GetAsync(client, "/api/v1/dashboard?preset=today");
        Assert.Equal("today", dashboard["preset"]!.GetValue<string>());
        Assert.True(dashboard["canViewReports"]!.GetValue<bool>());
        var data = dashboard["data"]!;
        var sales = data["sales"]!;
        Assert.Equal(525m, Dec(sales, "totalSales"));
        Assert.Equal(2, sales["invoiceCount"]!.GetValue<int>());
        Assert.Equal(500m, Dec(sales, "taxableAmount"));
        Assert.Equal(25m, Dec(sales, "gstAmount"));
        Assert.Equal(525m, Dec(sales, "todaySales"));
        Assert.Equal(525m, Dec(sales, "monthSales"));
        Assert.Equal(525m, Dec(sales, "netSales"));

        var orders = data["orders"]!;
        Assert.Equal(4, orders["totalOrders"]!.GetValue<int>());
        Assert.Equal(1, orders["cancelled"]!.GetValue<int>());
        Assert.Equal(0, orders["pendingConfirmation"]!.GetValue<int>());

        var invoices = data["invoices"]!;
        Assert.Equal(2, invoices["totalInvoices"]!.GetValue<int>());
        Assert.Equal(1, invoices["paid"]!.GetValue<int>());
        Assert.Equal(1, invoices["partiallyPaid"]!.GetValue<int>());
        Assert.Equal(1, invoices["cancelled"]!.GetValue<int>());
        Assert.Equal(110m, Dec(invoices, "outstandingAmount"));
        Assert.Equal(0m, Dec(invoices, "overdueAmount"));

        var payments = data["payments"]!;
        Assert.Equal(415m, Dec(payments, "received"));
        Assert.Equal(2, payments["paymentCount"]!.GetValue<int>());
        Assert.Equal(315m, Dec(payments["byMethod"]!.AsArray().Single(x => x!["key"]!.GetValue<string>() == "cash")!, "value"));

        var customers = data["customers"]!;
        Assert.Equal(1, customers["totalCustomers"]!.GetValue<int>());
        Assert.Equal(1, customers["newCustomers"]!.GetValue<int>());
        Assert.Equal(1, customers["activeCustomers"]!.GetValue<int>());
        Assert.Null(data["inventory"]);
        Assert.Equal(525m, Dec(Assert.Single(data["salesTrend"]!.AsArray())!, "value"));

        // The trend has a point for every day of the range; days without sales are zero, not skipped.
        var week = (await GetAsync(client, "/api/v1/dashboard?preset=last_7_days"))["data"]!["salesTrend"]!.AsArray();
        Assert.Equal(7, week.Count);
        Assert.Equal(525m, Dec(week[^1]!, "value"));
        Assert.All(week.Take(6), p => Assert.Equal(0m, Dec(p!, "value")));
        Assert.Equal(6, week.Zip(week.Skip(1)).Count(p => DateOnly.Parse(p.Second!["key"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture).DayNumber
            - DateOnly.Parse(p.First!["key"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture).DayNumber == 1));
        Assert.Equal("Report Rice", Assert.Single(data["topProducts"]!.AsArray())!["label"]!.GetValue<string>());
        Assert.Equal(4, data["recentOrders"]!.AsArray().Count);
        Assert.Equal(2, data["recentPayments"]!.AsArray().Count);

        // Sales reports split quantity, taxable value and GST; cancelled invoice D is left out everywhere.
        var period = await GetAsync(client, "/api/v1/reports/sales.period?preset=today&groupBy=day");
        var day = Assert.Single(period["rows"]!.AsArray())!;
        Assert.Equal(2, day["invoices"]!.GetValue<int>());
        Assert.Equal(5m, Dec(day, "quantity"));
        Assert.Equal(500m, Dec(day, "taxable"));
        Assert.Equal(12.5m, Dec(day, "cgst"));
        Assert.Equal(12.5m, Dec(day, "sgst"));
        Assert.Equal(25m, Dec(day, "gst"));
        Assert.Equal(525m, Dec(day, "total"));
        Assert.Equal(525m, Dec(period["totals"]!, "total"));

        var byProduct = await GetAsync(client, "/api/v1/reports/sales.product?preset=today");
        var product = Assert.Single(byProduct["rows"]!.AsArray())!;
        Assert.Equal(5m, Dec(product, "quantity"));
        Assert.Equal(25m, Dec(product, "gst"));
        Assert.Equal(525m, Dec(product, "total"));
        Assert.Equal(2, product["invoices"]!.GetValue<int>());
        Assert.Equal(5m, Dec(Assert.Single((await GetAsync(client, "/api/v1/reports/sales.sku"))["rows"]!.AsArray())!, "quantity"));
        Assert.Equal(525m, Dec((await GetAsync(client, "/api/v1/reports/sales.customer_type"))["totals"]!, "total"));
        Assert.Equal(5m, Dec(Assert.Single((await GetAsync(client, "/api/v1/reports/products.best_sellers"))["rows"]!.AsArray())!, "quantity"));

        // Payment reports come from payments, not invoice totals.
        var methods = await GetAsync(client, "/api/v1/reports/payments.methods?preset=today");
        Assert.Equal(415m, Dec(methods["totals"]!, "amount"));
        var partly = await GetAsync(client, "/api/v1/reports/payments.invoices?status=partially_paid");
        Assert.Equal(110m, Dec(Assert.Single(partly["rows"]!.AsArray())!, "outstanding"));
        Assert.Equal(2, (await GetAsync(client, "/api/v1/reports/payments.history?preset=today"))["totalCount"]!.GetValue<int>());
        var outstanding = Assert.Single((await GetAsync(client, "/api/v1/reports/payments.outstanding"))["rows"]!.AsArray())!;
        Assert.Equal(110m, Dec(outstanding, "outstanding"));
        Assert.Equal(110m, Dec(outstanding, "netBalance"));

        // Order and customer reports, with sorting, paging and validation.
        var statuses = (await GetAsync(client, "/api/v1/reports/orders.status?preset=today"))["rows"]!.AsArray();
        Assert.Equal(1, statuses.Single(x => x!["status"]!.GetValue<string>() == "cancelled")!["orders"]!.GetValue<int>());
        var paged = await GetAsync(client, "/api/v1/reports/orders.list?preset=today&sort=orderValue&descending=false&pageSize=2&page=2");
        Assert.Equal(4, paged["totalCount"]!.GetValue<int>());
        Assert.Equal(2, paged["totalPages"]!.GetValue<int>());
        Assert.Equal("orderValue", paged["sort"]!.GetValue<string>());
        Assert.Equal(2, paged["rows"]!.AsArray().Count);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/reports/customers.purchase_history")).StatusCode);
        Assert.Equal(2, (await GetAsync(client, $"/api/v1/reports/customers.purchase_history?customerId={s.CustomerId}"))["totalCount"]!.GetValue<int>());
        Assert.Equal(525m, Dec(Assert.Single((await GetAsync(client, "/api/v1/reports/customers.top"))["rows"]!.AsArray())!, "total"));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/reports/sales.period?groupBy=fortnight")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/reports/sales.period?pageSize=100000")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/reports/sales.nothing")).StatusCode);

        // A settled return: credit note and refund reduce net sales; money received is unchanged.
        var returnId = Id(await ReadAsync(await client.PostAsJsonAsync("/api/v1/returns", new
        {
            invoiceId = invoiceA, reasonCode = "damaged", submit = true,
            items = new[] { new { invoiceItemId = lineA, quantity = 1m, condition = "damaged" } },
        }), HttpStatusCode.Created), "salesReturnId");
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/returns/{returnId}/approve", new { }), HttpStatusCode.OK);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/returns/{returnId}/refunds", new { amount = 105m, paymentMethodId = cash }), HttpStatusCode.OK);
        var afterReturn = (await GetAsync(client, "/api/v1/dashboard?preset=today"))["data"]!;
        Assert.Equal(105m, Dec(afterReturn["sales"]!, "returnsAmount"));
        Assert.Equal(420m, Dec(afterReturn["sales"]!, "netSales"));
        Assert.Equal(415m, Dec(afterReturn["payments"]!, "received"));
        Assert.Equal(1, afterReturn["returns"]!["returns"]!.GetValue<int>());
        Assert.Equal(105m, Dec(afterReturn["returns"]!, "refunded"));
        Assert.Equal(1, afterReturn["returns"]!["creditNotes"]!.GetValue<int>());
        Assert.Equal(1m, Dec(Assert.Single((await GetAsync(client, "/api/v1/reports/returns.product"))["rows"]!.AsArray())!, "quantity"));
        Assert.Equal(105m, Dec((await GetAsync(client, "/api/v1/reports/returns.refunds"))["totals"]!, "amount"));
        Assert.Equal(1, (await GetAsync(client, "/api/v1/reports/returns.credit_notes"))["totalCount"]!.GetValue<int>());
    }

    [Fact]
    public async Task DatePresetsUseTheShopCalendarAndOverdueFollowsTheDueDate()
    {
        var s = await SetupAsync("rep-dates");
        using var client = fixture.Client(s.Owner.Token);
        var (invoiceId, _, orderId) = await InvoiceAsync(client, s, 2);
        var monthStart = new DateOnly(s.Today.Year, s.Today.Month, 1);
        var previousMonth = monthStart.AddMonths(-1);

        // Move the invoice to the first day of last month (due a week later) and the order to 23:00 yesterday, shop time.
        // Issued invoices are immutable, so this test-only back-dating runs with triggers off for its own session.
        await ApiTestFixture.ExecuteAsync($"""
            SET session_replication_role = replica;
            UPDATE invoices SET invoice_date = '{previousMonth:yyyy-MM-dd}', due_date = '{previousMonth.AddDays(7):yyyy-MM-dd}' WHERE invoice_id = '{invoiceId}';
            UPDATE orders SET created_at = ('{s.Today:yyyy-MM-dd} 00:00'::timestamp AT TIME ZONE 'Asia/Kolkata') - interval '1 hour' WHERE order_id = '{orderId}';
            """);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/payments", new
        {
            paymentMethodId = await MethodAsync(client, "cash"), amount = 50m, paymentDate = s.Today.AddDays(-1),
        }), HttpStatusCode.Created);

        Assert.Equal(0m, Dec((await GetAsync(client, "/api/v1/dashboard?preset=this_month"))["data"]!["sales"]!, "totalSales"));
        var previous = (await GetAsync(client, "/api/v1/dashboard?preset=previous_month"))["data"]!;
        Assert.Equal(210m, Dec(previous["sales"]!, "totalSales"));
        Assert.Equal(previousMonth, Day(previous, "from"));
        Assert.Equal(monthStart.AddDays(-1), Day(previous, "to"));
        var custom = await GetAsync(client, $"/api/v1/dashboard?preset=custom&from={previousMonth:yyyy-MM-dd}&to={previousMonth:yyyy-MM-dd}");
        Assert.Equal(210m, Dec(custom["data"]!["sales"]!, "totalSales"));
        Assert.Equal(210m, Dec((await GetAsync(client, $"/api/v1/reports/sales.period?from={previousMonth:yyyy-MM-dd}&to={s.Today:yyyy-MM-dd}&groupBy=month"))["totals"]!, "total"));

        // Payments by payment date; the order by its creation instant in the shop's time zone.
        Assert.Equal(0m, Dec((await GetAsync(client, "/api/v1/dashboard?preset=today"))["data"]!["payments"]!, "received"));
        Assert.Equal(50m, Dec((await GetAsync(client, "/api/v1/dashboard?preset=yesterday"))["data"]!["payments"]!, "received"));
        Assert.Equal(50m, Dec((await GetAsync(client, "/api/v1/dashboard?preset=last_7_days"))["data"]!["payments"]!, "received"));
        Assert.Equal(0, (await GetAsync(client, "/api/v1/reports/orders.list?preset=today"))["totalCount"]!.GetValue<int>());
        Assert.Equal(1, (await GetAsync(client, "/api/v1/reports/orders.list?preset=yesterday"))["totalCount"]!.GetValue<int>());
        Assert.Equal(1, (await GetAsync(client, "/api/v1/reports/orders.list?preset=last_30_days"))["totalCount"]!.GetValue<int>());

        // Overdue: unpaid balance past its due date, whatever the selected period.
        var invoices = (await GetAsync(client, "/api/v1/dashboard?preset=today"))["data"]!["invoices"]!;
        Assert.Equal(160m, Dec(invoices, "overdueAmount"));
        Assert.Equal(160m, Dec(invoices, "outstandingAmount"));
        var overdue = Assert.Single((await GetAsync(client, "/api/v1/reports/payments.invoices?status=overdue"))["rows"]!.AsArray())!;
        Assert.Equal("overdue", overdue["paymentStatus"]!.GetValue<string>());

        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/dashboard?preset=fortnight")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/dashboard?preset=all")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/v1/dashboard?from={s.Today:yyyy-MM-dd}&to={s.Today.AddDays(-1):yyyy-MM-dd}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/dashboard?preset=custom")).StatusCode);
    }

    [Fact]
    public async Task PermissionsTenantsAndInventorySettingDecideWhatCanBeSeen()
    {
        var s = await SetupAsync("rep-perm");
        using var owner = fixture.Client(s.Owner.Token);
        await InvoiceAsync(owner, s, 1);

        var cashier = await MemberAsync(s, "cashier");
        var cashierDashboard = (await GetAsync(cashier, "/api/v1/dashboard"))["data"]!;
        Assert.Equal(105m, Dec(cashierDashboard["sales"]!, "totalSales"));
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync("/api/v1/reports")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync("/api/v1/reports/sales.product")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync("/api/v1/reports/sales.product/export?format=csv")).StatusCode);

        var sales = await MemberAsync(s, "sales_staff");
        var salesDashboard = await GetAsync(sales, "/api/v1/dashboard");
        Assert.False(salesDashboard["canViewReports"]!.GetValue<bool>());
        Assert.Null(salesDashboard["data"]!["sales"]);
        Assert.Null(salesDashboard["data"]!["payments"]);
        Assert.NotNull(salesDashboard["data"]!["orders"]);
        Assert.Empty(salesDashboard["data"]!["topProducts"]!.AsArray());

        // The inventory manager reports on stock only, and only while the shop tracks inventory.
        var stockKeeper = await MemberAsync(s, "inventory_manager");
        var catalogue = await GetAsync(stockKeeper, "/api/v1/reports");
        Assert.Empty(catalogue["reports"]!.AsArray());
        Assert.False(catalogue["inventoryEnabled"]!.GetValue<bool>());
        await ExpectConflict(stockKeeper.GetAsync("/api/v1/reports/inventory.stock"), "inventory_disabled");
        Assert.Equal(HttpStatusCode.Forbidden, (await stockKeeper.GetAsync("/api/v1/reports/sales.product")).StatusCode);
        Assert.DoesNotContain("inventory", (await GetAsync(owner, "/api/v1/reports"))["areas"]!.AsArray().Select(x => x!.GetValue<string>()));

        var settings = await ReadAsync(await owner.PutAsJsonAsync("/api/v1/inventory/settings", new
        {
            inventoryEnabled = true, allowNegativeStock = false, lowStockAlertsEnabled = true, reserveStockOnConfirmation = true,
            requireAdjustmentApproval = true, stockValuationMethod = "weighted_average", defaultWarehouseId = (Guid?)null,
        }), HttpStatusCode.OK);
        var warehouseId = Id(settings, "defaultWarehouseId");
        await ReadAsync(await owner.PostAsJsonAsync("/api/v1/inventory/stock-in", new
        {
            warehouseId, items = new[] { new { productSkuId = s.SkuId, quantity = 10m, unitCost = 50m } },
        }), HttpStatusCode.Created);
        await ReadAsync(await owner.PutAsJsonAsync("/api/v1/inventory/thresholds", new
        {
            items = new[] { new { productSkuId = s.SkuId, warehouseId, minimumQuantity = 20m } },
        }), HttpStatusCode.OK);

        var stockCatalogue = await GetAsync(stockKeeper, "/api/v1/reports");
        Assert.Equal(["inventory"], stockCatalogue["areas"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.Equal(10m, Dec(Assert.Single((await GetAsync(stockKeeper, "/api/v1/reports/inventory.stock"))["rows"]!.AsArray())!, "onHand"));
        Assert.Equal(500m, Dec((await GetAsync(stockKeeper, "/api/v1/reports/inventory.valuation"))["totals"]!, "value"));
        Assert.Equal(1, (await GetAsync(stockKeeper, "/api/v1/reports/inventory.low_stock"))["totalCount"]!.GetValue<int>());
        var inventory = (await GetAsync(owner, "/api/v1/dashboard"))["data"]!["inventory"]!;
        Assert.Equal(1, inventory["lowStockCount"]!.GetValue<int>());
        Assert.Equal(10m, Dec(inventory, "availableQuantity"));
        Assert.Equal(20m, Dec((await GetAsync(cashier, "/api/v1/dashboard"))["data"]!["inventory"]!["lowStock"]![0]!, "minimum"));

        // Another business sees none of this and cannot point a report at this shop.
        var other = await fixture.OnboardAsync("rep-perm-other");
        using var otherClient = fixture.Client(other.Token);
        Assert.Equal(0m, Dec((await GetAsync(otherClient, "/api/v1/dashboard"))["data"]!["sales"]!, "totalSales"));
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync($"/api/v1/reports/sales.product?shopId={s.Owner.ShopId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync($"/api/v1/dashboard?shopId={s.Owner.ShopId}")).StatusCode);
        Assert.Equal(0, (await GetAsync(otherClient, "/api/v1/reports/payments.outstanding"))["totalCount"]!.GetValue<int>());
    }

    [Fact]
    public async Task ExportsMatchTheReportAndLargeOnesAreBuiltInTheBackground()
    {
        var s = await SetupAsync("rep-export");
        using var client = fixture.Client(s.Owner.Token);
        for (var quantity = 1; quantity <= 4; quantity++) await InvoiceAsync(client, s, quantity);

        // Small exports come straight back: same rows and totals as the screen.
        var csv = await client.GetAsync("/api/v1/reports/sales.product/export?format=csv&preset=today");
        Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
        Assert.Equal("text/csv", csv.Content.Headers.ContentType!.MediaType);
        Assert.StartsWith("sales-product-", csv.Content.Headers.ContentDisposition!.FileName!.Trim('"'), StringComparison.Ordinal);
        var lines = Lines(await csv.Content.ReadAsStringAsync());
        Assert.Equal(3, lines.Count);
        Assert.StartsWith("Product,Category", lines[0], StringComparison.Ordinal);
        Assert.Contains("1050.00", lines[1], StringComparison.Ordinal);
        Assert.StartsWith("Total,", lines[2], StringComparison.Ordinal);
        Assert.Contains("1050.00", lines[2], StringComparison.Ordinal);
        Assert.Contains(",10,", lines[2], StringComparison.Ordinal);

        var xlsx = await client.GetAsync("/api/v1/reports/sales.product/export?format=xlsx&preset=today");
        Assert.Equal("PK", Encoding.ASCII.GetString((await xlsx.Content.ReadAsByteArrayAsync())[..2]));
        var pdf = await client.GetAsync("/api/v1/reports/payments.outstanding/export?format=pdf");
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
        Assert.Equal("%PDF", Encoding.ASCII.GetString((await pdf.Content.ReadAsByteArrayAsync())[..4]));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/reports/sales.product/export?format=docx")).StatusCode);

        // Four invoices exceed the test threshold (3 rows): the export is queued for the worker.
        var queued = await ReadAsync(await client.GetAsync("/api/v1/reports/payments.invoices/export?format=csv&sort=total&descending=true"), HttpStatusCode.Accepted);
        Assert.Equal("queued", queued["status"]!.GetValue<string>());
        var exportId = Id(queued, "reportExportId");
        await ExpectConflict(client.GetAsync($"/api/v1/reports/exports/{exportId}/download"), "export_not_ready");
        Assert.Equal(1, (await GetAsync(client, "/api/v1/reports/exports"))["totalCount"]!.GetValue<int>());

        await DispatchAsync();
        var done = await GetAsync(client, $"/api/v1/reports/exports/{exportId}");
        Assert.Equal("completed", done["status"]!.GetValue<string>());
        Assert.Equal(4, done["rowCount"]!.GetValue<int>());
        var file = await client.GetAsync($"/api/v1/reports/exports/{exportId}/download");
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        var rows = Lines(await file.Content.ReadAsStringAsync());
        Assert.Equal(6, rows.Count);
        Assert.Contains("420.00", rows[1], StringComparison.Ordinal);
        Assert.Contains("105.00", rows[4], StringComparison.Ordinal);
        Assert.StartsWith("Total,", rows[5], StringComparison.Ordinal);
        Assert.Contains("1050.00", rows[5], StringComparison.Ordinal);

        // Only the requester can see or download an export.
        var manager = await MemberAsync(s, "shop_manager");
        Assert.Equal(HttpStatusCode.NotFound, (await manager.GetAsync($"/api/v1/reports/exports/{exportId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await manager.GetAsync($"/api/v1/reports/exports/{exportId}/download")).StatusCode);
        Assert.Equal(0, (await GetAsync(manager, "/api/v1/reports/exports"))["totalCount"]!.GetValue<int>());
    }

    [Fact]
    public async Task DashboardCacheIsPerTenantAndShopAndRefreshesWhenDataChanges()
    {
        var s = await SetupAsync("rep-cache");
        using var client = fixture.Client(s.Owner.Token);
        var (invoiceId, _, _) = await InvoiceAsync(client, s, 1);

        var first = (await GetAsync(client, "/api/v1/dashboard?preset=today"))["data"]!;
        var second = (await GetAsync(client, "/api/v1/dashboard?preset=today"))["data"]!;
        Assert.Equal(first["generatedAt"]!.GetValue<DateTimeOffset>(), second["generatedAt"]!.GetValue<DateTimeOffset>());
        var cachedVersion = await VersionAsync(s.Owner.TenantId, s.Owner.ShopId);

        // The entry is stored under this tenant and shop only.
        var range = await GetAsync(client, "/api/v1/dashboard?preset=today");
        var day = Day(range["data"]!, "from");
        var cache = fixture.Factory.Services.GetRequiredService<IDistributedCache>();
        var sections = DashboardSections.Approvals | DashboardSections.Sales | DashboardSections.Orders | DashboardSections.Invoices
            | DashboardSections.Payments | DashboardSections.Customers | DashboardSections.Returns | DashboardSections.Inventory;
        var key = ReportService.DashboardCacheKey(s.Owner.TenantId, s.Owner.ShopId, cachedVersion,
            new DashboardQuery(s.Owner.TenantId, s.Owner.ShopId, day, day, default, default, day, default, default, sections & ~DashboardSections.Inventory, false));
        Assert.NotNull(await cache.GetStringAsync(key));
        Assert.Contains(s.Owner.TenantId.ToString("N"), key, StringComparison.Ordinal);

        // Another business asking for the same range gets its own figures.
        var other = await fixture.OnboardAsync("rep-cache-other");
        using var otherClient = fixture.Client(other.Token);
        Assert.Equal(0m, Dec((await GetAsync(otherClient, "/api/v1/dashboard?preset=today"))["data"]!["sales"]!, "totalSales"));
        Assert.Equal(cachedVersion, await VersionAsync(s.Owner.TenantId, s.Owner.ShopId));

        // A payment commits a change: the generation moves on and the next dashboard is rebuilt.
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/payments", new
        {
            paymentMethodId = await MethodAsync(client, "cash"), amount = 105m,
        }), HttpStatusCode.Created);
        Assert.NotEqual(cachedVersion, await VersionAsync(s.Owner.TenantId, s.Owner.ShopId));
        var third = (await GetAsync(client, "/api/v1/dashboard?preset=today"))["data"]!;
        Assert.Equal(105m, Dec(third["payments"]!, "received"));
        Assert.Equal(1, third["invoices"]!["paid"]!.GetValue<int>());
        Assert.NotEqual(first["generatedAt"]!.GetValue<DateTimeOffset>(), third["generatedAt"]!.GetValue<DateTimeOffset>());

        // Reads do not move the generation; the other business's changes do not touch this one.
        var settled = await VersionAsync(s.Owner.TenantId, s.Owner.ShopId);
        await GetAsync(client, "/api/v1/reports/sales.product");
        await fixture.OnboardAsync("rep-cache-third");
        Assert.Equal(settled, await VersionAsync(s.Owner.TenantId, s.Owner.ShopId));
    }

    [Fact]
    public async Task BulkOrdersAndPartialFulfillmentAreReportedWithoutDoubleCounting()
    {
        var s = await SetupAsync("rep-bulk", partialFulfillment: true);
        using var client = fixture.Client(s.Owner.Token);
        var order = (await ReadAsync(await client.PostAsJsonAsync("/api/v1/bulk-orders", new
        {
            customerId = s.CustomerId, fulfillmentType = "collection", placeOfSupplyState = "Maharashtra",
            items = new[] { new { productSkuId = s.SkuId, quantity = 10m } },
        }), HttpStatusCode.Created))["order"]!;
        var orderId = Id(order, "orderId");
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{orderId}/submit", new { }), HttpStatusCode.OK);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{orderId}/confirm", new { remark = "OK" }), HttpStatusCode.OK);
        var itemId = Id(order["items"]![0]!, "orderItemId");
        var fulfillment = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/bulk-orders/{orderId}/fulfillments", new
        {
            scheduledDate = s.Today, fulfillmentType = "collection", items = new[] { new { orderItemId = itemId, plannedQuantity = 5m } },
        }), HttpStatusCode.OK);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/bulk-orders/{orderId}/fulfillments/{Id(fulfillment, "orderFulfillmentId")}/record", new
        {
            fulfilledDate = s.Today, items = new[] { new { orderItemId = itemId, fulfilledQuantity = 4m } },
        }), HttpStatusCode.OK);

        var pending = Assert.Single((await GetAsync(client, "/api/v1/reports/orders.bulk_pending"))["rows"]!.AsArray())!;
        Assert.Equal(10m, Dec(pending, "ordered"));
        Assert.Equal(4m, Dec(pending, "fulfilled"));
        Assert.Equal(6m, Dec(pending, "pending"));
        var history = Assert.Single((await GetAsync(client, "/api/v1/reports/orders.fulfillments?preset=today"))["rows"]!.AsArray())!;
        Assert.Equal(5m, Dec(history, "planned"));
        Assert.Equal(4m, Dec(history, "fulfilled"));
        Assert.Equal(1m, Dec(history, "shortfall"));
        var dashboard = (await GetAsync(client, "/api/v1/dashboard?preset=today"))["data"]!["orders"]!;
        Assert.Equal(6m, Dec(dashboard, "pendingBulkQuantity"));
        Assert.Equal(1, dashboard["bulkOrders"]!.GetValue<int>());
        Assert.Equal(1, (await GetAsync(client, "/api/v1/reports/orders.list?bulkOnly=true"))["totalCount"]!.GetValue<int>());
    }

    [Fact]
    public async Task EveryReportRunsAndSortsByEachColumnAndExports()
    {
        var s = await SetupAsync("rep-all");
        using var client = fixture.Client(s.Owner.Token);
        var settings = await ReadAsync(await client.PutAsJsonAsync("/api/v1/inventory/settings", new
        {
            inventoryEnabled = true, allowNegativeStock = true, lowStockAlertsEnabled = true, reserveStockOnConfirmation = false,
            requireAdjustmentApproval = false, stockValuationMethod = "fifo", defaultWarehouseId = (Guid?)null,
        }), HttpStatusCode.OK);
        await ReadAsync(await client.PostAsJsonAsync("/api/v1/inventory/stock-in", new
        {
            warehouseId = Id(settings, "defaultWarehouseId"), items = new[] { new { productSkuId = s.SkuId, quantity = 20m, unitCost = 60m } },
        }), HttpStatusCode.Created);
        var (invoiceId, lineId, _) = await InvoiceAsync(client, s, 2);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/payments", new
        {
            paymentMethodId = await MethodAsync(client, "cash"), amount = 210m,
        }), HttpStatusCode.Created);
        var returnId = Id(await ReadAsync(await client.PostAsJsonAsync("/api/v1/returns", new
        {
            invoiceId, reasonCode = "damaged", submit = true,
            items = new[] { new { invoiceItemId = lineId, quantity = 1m, condition = "damaged" } },
        }), HttpStatusCode.Created), "salesReturnId");
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/returns/{returnId}/approve", new { }), HttpStatusCode.OK);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/returns/{returnId}/customer-credit", new { amount = 105m }), HttpStatusCode.OK);

        var catalogue = await GetAsync(client, "/api/v1/reports");
        var reports = catalogue["reports"]!.AsArray();
        Assert.Equal(42, reports.Count);
        Assert.Equal(ReportAreas.All, catalogue["areas"]!.AsArray().Select(x => x!.GetValue<string>()));
        foreach (var report in reports)
        {
            var key = report!["key"]!.GetValue<string>();
            var query = key == "customers.purchase_history" ? $"customerId={s.CustomerId}&preset=all" : "preset=all";
            foreach (var column in report["columns"]!.AsArray().Where(x => x!["sortable"]!.GetValue<bool>()))
            {
                var response = await client.GetAsync($"/api/v1/reports/{key}?{query}&sort={column!["key"]!.GetValue<string>()}&descending=true");
                Assert.True(response.StatusCode == HttpStatusCode.OK, $"{key} sorted by {column["key"]}: {await response.Content.ReadAsStringAsync()}");
            }
            var export = await client.GetAsync($"/api/v1/reports/{key}/export?format=csv&{query}");
            Assert.True(export.StatusCode is HttpStatusCode.OK or HttpStatusCode.Accepted, $"{key} export: {await export.Content.ReadAsStringAsync()}");
        }

        Assert.Equal(105m, Dec(Assert.Single((await GetAsync(client, "/api/v1/reports/customers.credit"))["rows"]!.AsArray())!, "balance"));
        Assert.Equal(1, (await GetAsync(client, "/api/v1/reports/returns.reasons?preset=all"))["totalCount"]!.GetValue<int>());
        Assert.Equal(1, (await GetAsync(client, "/api/v1/reports/returns.credits?preset=all"))["totalCount"]!.GetValue<int>());
        Assert.Equal(1, (await GetAsync(client, "/api/v1/reports/products.price_history?preset=all"))["totalCount"]!.GetValue<int>());
        // Stock leaves on order completion, not on invoicing: 20 units at 60.00 are still on hand.
        Assert.Equal(1200m, Dec((await GetAsync(client, "/api/v1/reports/inventory.valuation"))["totals"]!, "value"));
        await DispatchAsync();
    }

    // ---- helpers ----

    private sealed record Setup(OnboardedOwner Owner, DateOnly Today, Guid CustomerId, Guid SkuId);

    private static decimal Dec(JsonNode node, string property) => node[property]!.GetValue<decimal>();

    private static Guid Id(JsonNode node, string property) => node[property]!.GetValue<Guid>();

    private static DateOnly Day(JsonNode node, string property) =>
        DateOnly.Parse(node[property]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture);

    private static List<string> Lines(string text) =>
        text.TrimStart('﻿').Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private async Task<HttpClient> MemberAsync(Setup s, string role)
    {
        var user = await fixture.CreateUserAsync("rep-" + role);
        await fixture.AddMemberAsync(s.Owner.TenantId, user.UserId, role);
        return fixture.Client(fixture.Token(user, s.Owner.TenantId, s.Owner.ShopId));
    }

    private async Task<string> VersionAsync(Guid tenantId, Guid shopId)
    {
        var cache = fixture.Factory.Services.GetRequiredService<IDistributedCache>();
        // Stored JSON-encoded by the cache service.
        return System.Text.Json.JsonSerializer.Deserialize<string>((await cache.GetStringAsync(ReportCacheVersion.Key(tenantId, shopId)))!)!;
    }

    /// <summary>Runs the worker's outbox dispatch with the real export handler, as the background service does.</summary>
    private async Task DispatchAsync()
    {
        await using var db = new VyaparDbContext(new DbContextOptionsBuilder<VyaparDbContext>().UseNpgsql(ApiTestFixture.AppConnectionString).Options, new TenantContext());
        var handler = new ReportExportOutboxHandler(fixture.Factory.Services.GetRequiredService<IServiceScopeFactory>(), fixture.Factory.Services.GetRequiredService<Vyapar.Infrastructure.Notifications.TenantWorkRunner>());
        var dispatcher = new OutboxDispatcher(new OutboxStore(db), [handler], Microsoft.Extensions.Options.Options.Create(new Vyapar.Infrastructure.Configuration.OutboxOptions()), new Vyapar.Infrastructure.Configuration.WorkerIdentity(), NullLogger<OutboxDispatcher>.Instance);
        while (await dispatcher.DispatchAsync(100, CancellationToken.None) > 0) { }
    }

    private static async Task<Guid> DraftAsync(HttpClient client, Setup s, decimal quantity) =>
        Id(await ReadAsync(await client.PostAsJsonAsync("/api/v1/orders", new
        {
            customerId = s.CustomerId, fulfillmentType = "collection", placeOfSupplyState = "Maharashtra",
            items = new[] { new { productSkuId = s.SkuId, quantity } },
        }), HttpStatusCode.Created), "orderId");

    /// <summary>A confirmed order for <paramref name="quantity"/> units, invoiced in full.</summary>
    private static async Task<(Guid InvoiceId, Guid LineId, Guid OrderId)> InvoiceAsync(HttpClient client, Setup s, decimal quantity)
    {
        var orderId = await DraftAsync(client, s, quantity);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{orderId}/submit", new { }), HttpStatusCode.OK);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{orderId}/confirm", new { remark = "OK" }), HttpStatusCode.OK);
        var invoice = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{orderId}/invoices", new { }), HttpStatusCode.Created);
        return (Id(invoice, "invoiceId"), Id(invoice["items"]![0]!, "invoiceItemId"), orderId);
    }

    private async Task<Setup> SetupAsync(string label, bool partialFulfillment = false)
    {
        var owner = await fixture.OnboardAsync(label);
        using var client = fixture.Client(owner.Token);
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/shops/{owner.ShopId}/settings", new
        {
            general = new { displayName = "Report Kirana", defaultLanguage = "en", timeZone = "Asia/Kolkata", dateFormat = "dd-MM-yyyy", currencyCode = "INR" },
            billing = new { invoiceFooterText = "Thank you", showLogoOnInvoice = false, defaultPaymentTermsDays = 7 },
            tax = new { gstEnabled = true, gstCalculationMode = "exclusive", businessGstin = "27AAPFU0939F1ZV" },
            orders = new { orderNumberPrefix = "ORD-", priceLockMode = "at_confirmation", requireOwnerConfirmation = true, allowPartialFulfillment = partialFulfillment },
            inventory = new { inventoryEnabled = false, allowNegativeStock = false },
        }), HttpStatusCode.OK);
        var customerId = Id(await ReadAsync(await client.PostAsJsonAsync("/api/v1/customers", new
        {
            customerName = "Report Traders", mobileNumber = "+919811100003", customerTypeId = RetailType, billingAddressLine1 = "9 Mill Road",
            city = "Pune", state = "Maharashtra", country = "India", pinCode = "411002",
        }), HttpStatusCode.Created), "customerId");
        var category = await ReadAsync(await client.PostAsJsonAsync("/api/v1/product-categories", new { categoryName = "Report Grains" }), HttpStatusCode.Created);
        var productId = Id(await ReadAsync(await client.PostAsJsonAsync("/api/v1/products", new
        {
            productName = "Report Rice", productCategoryId = Id(category, "productCategoryId"), baseUnitId = Kg,
        }), HttpStatusCode.Created), "productId");
        var packaging = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/products/{productId}/packaging", new
        {
            packagingType = "fixed", sellingUnitId = Packet, packQuantity = 1m, packUnitId = Kg,
        }), HttpStatusCode.Created);
        var skuId = Id(await ReadAsync(await client.PostAsJsonAsync($"/api/v1/products/{productId}/skus", new
        {
            productPackagingOptionId = Id(packaging, "productPackagingOptionId"), skuCode = "REP-RICE-1KG",
        }), HttpStatusCode.Created), "productSkuId");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata")).DateTime);
        var rate = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/shops/{owner.ShopId}/gst/rates", new
        {
            rateCode = "REP5", rateName = "Five", ratePercentage = 5m, effectiveFrom = today.AddDays(-90), effectiveTo = (DateOnly?)null,
        }), HttpStatusCode.Created);
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/shops/{owner.ShopId}/gst/products/{productId}/configurations", new
        {
            productSkuId = skuId, gstTaxRateId = Id(rate, "gstTaxRateId"), isTaxExempt = false, hsnSacCode = "100630",
        }), HttpStatusCode.OK);
        var priceList = await ReadAsync(await client.PostAsJsonAsync("/api/v1/price-lists", new
        {
            priceListName = "Report retail", priceListType = "retail", isDefault = true,
        }), HttpStatusCode.Created);
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/price-lists/{Id(priceList, "priceListId")}/items", new
        {
            productSkuId = skuId, sellingPrice = 100m, reason = "Launch price",
        }), HttpStatusCode.OK);
        return new Setup(owner, today, customerId, skuId);
    }

    private static async Task<Guid> MethodAsync(HttpClient client, string code) =>
        Id((await GetArrayAsync(client, "/api/v1/payment-methods")).Single(x => x!["methodCode"]!.GetValue<string>() == code)!, "paymentMethodId");

    private static async Task ExpectConflict(Task<HttpResponseMessage> request, string code)
    {
        using var response = await request;
        var body = await ReadAsync(response, HttpStatusCode.Conflict);
        Assert.Equal(code, body["code"]!.GetValue<string>());
    }
}
