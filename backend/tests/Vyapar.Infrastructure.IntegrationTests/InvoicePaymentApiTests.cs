#pragma warning disable CA1861 // inline request payloads in tests
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Npgsql;
using static Vyapar.Infrastructure.IntegrationTests.ApiJson;

namespace Vyapar.Infrastructure.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public sealed class InvoicePaymentApiTests(ApiTestFixture fixture)
{
    private static readonly Guid Kg = Guid.Parse("00000000-0000-0000-0000-000000003001");
    private static readonly Guid Packet = Guid.Parse("00000000-0000-0000-0000-000000003008");
    private static readonly Guid RetailType = Guid.Parse("00000000-0000-0000-0000-000000002001");

    [Fact]
    public async Task NormalOrderInvoiceCopiesOrderAmountsAndKeepsSnapshots()
    {
        var s = await SetupAsync("inv-normal");
        using var client = fixture.Client(s.Owner.Token);
        var order = await ConfirmedOrderAsync(client, s, quantity: 2);
        var orderId = Id(order, "orderId");

        var preview = await GetAsync(client, $"/api/v1/orders/{orderId}/invoiceable");
        Assert.True(preview["canInvoice"]!.GetValue<bool>());
        Assert.Equal(order["grandTotal"]!.GetValue<decimal>(), preview["total"]!.GetValue<decimal>());

        var invoice = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{orderId}/invoices", new
        {
            paymentTermsDays = 15,
            notes = "Deliver to back gate",
            adjustments = new[] { new { adjustmentType = "charge", description = "Delivery charge", amount = 25.5m } },
            roundOff = true,
        }), HttpStatusCode.Created);

        // Number: prefix + sequence + financial-year suffix (INV-1-26 for FY 2026-27).
        var year = FinancialYearStart(s.Today);
        Assert.Equal($"INV-1-{year % 100:00}", invoice["invoiceNumber"]!.GetValue<string>());
        Assert.Equal("full_order", invoice["invoiceType"]!.GetValue<string>());
        Assert.Equal("unpaid", invoice["paymentStatus"]!.GetValue<string>());
        Assert.Equal(s.Today.AddDays(15).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), invoice["dueDate"]!.GetValue<string>());
        Assert.Equal("Net 15 days", invoice["paymentTerms"]!.GetValue<string>());

        // Lines are the confirmed order lines, unchanged: price, discount, taxable value, GST split and snapshot.
        var orderItem = order["items"]![0]!;
        var line = invoice["items"]![0]!;
        foreach (var field in new[] { "unitPrice", "discountAmount", "taxableAmount", "cgstAmount", "sgstAmount", "igstAmount", "taxAmount", "finalLineAmount", "quantity" })
            Assert.Equal(orderItem[field]!.GetValue<decimal>(), line[field]!.GetValue<decimal>());
        Assert.True(JsonNode.DeepEquals(orderItem["taxSnapshot"], line["taxSnapshot"]), "The invoice line keeps the order line's GST snapshot.");
        Assert.Equal("100630", line["hsnSacCode"]!.GetValue<string>());
        Assert.Equal(5m, line["gstRate"]!.GetValue<decimal>());

        // Totals: lines 210.00 (200 + 5% GST, exclusive) + delivery 25.50 = 235.50, rounded off to 236.00.
        Assert.Equal(210m, order["grandTotal"]!.GetValue<decimal>());
        Assert.Equal(200m, invoice["taxableAmount"]!.GetValue<decimal>());
        Assert.Equal(5m, invoice["cgstAmount"]!.GetValue<decimal>());
        Assert.Equal(5m, invoice["sgstAmount"]!.GetValue<decimal>());
        Assert.Equal(26m, invoice["adjustmentAmount"]!.GetValue<decimal>());
        Assert.Equal(236m, invoice["grandTotal"]!.GetValue<decimal>());
        Assert.Equal(236m, invoice["outstandingAmount"]!.GetValue<decimal>());
        Assert.Equal("Rupees Two Hundred Thirty-Six Only", invoice["amountInWords"]!.GetValue<string>());
        Assert.Equal(["charge", "round_off"], invoice["adjustments"]!.AsArray().Select(x => x!["adjustmentType"]!.GetValue<string>()));
        Assert.Equal(5m, invoice["gstBreakdown"]![0]!["gstRate"]!.GetValue<decimal>());
        Assert.Equal("Sharma Kirana", invoice["seller"]!["name"]!.GetValue<string>());
        Assert.Equal("27AAPFU0939F1ZV", invoice["seller"]!["gstin"]!.GetValue<string>());
        Assert.Equal("Asha Traders", invoice["customer"]!["name"]!.GetValue<string>());
        Assert.Equal("Goods once sold are not taken back.", invoice["termsAndConditions"]!.GetValue<string>());

        // The order is untouched apart from billing: same prices and totals.
        var orderAfter = await GetAsync(client, $"/api/v1/orders/{orderId}");
        Assert.Equal(order["grandTotal"]!.GetValue<decimal>(), orderAfter["grandTotal"]!.GetValue<decimal>());
        Assert.Equal(order["items"]![0]!["unitPrice"]!.GetValue<decimal>(), orderAfter["items"]![0]!["unitPrice"]!.GetValue<decimal>());

        // Invoicing again, or cancelling the invoiced order, is refused.
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/orders/{orderId}/invoices", new { }), "order_already_invoiced");
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/orders/{orderId}/cancel", new { reason = "Changed mind" }), "order_has_invoice");
        Assert.False((await GetAsync(client, $"/api/v1/orders/{orderId}/invoiceable"))["canInvoice"]!.GetValue<bool>());
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/bulk-orders/{orderId}/invoices", new { }), "not_a_bulk_order");

        // Master data changes never rewrite the issued invoice.
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/price-lists/{s.PriceListId}/items", new { productSkuId = s.SkuId, sellingPrice = 150m, reason = "Supplier price rise" }), HttpStatusCode.OK);
        await ApiTestFixture.ExecuteAsync($"UPDATE customers SET customer_name = 'Renamed Customer' WHERE customer_id = '{s.CustomerId}'");
        await ApiTestFixture.ExecuteAsync($"UPDATE products SET product_name = 'Renamed Rice' WHERE product_id = '{s.ProductId}'");
        await ApiTestFixture.ExecuteAsync($"UPDATE shops SET shop_name = 'Renamed Shop' WHERE shop_id = '{s.Owner.ShopId}'");
        var reloaded = await GetAsync(client, $"/api/v1/invoices/{Id(invoice, "invoiceId")}");
        Assert.Equal("Asha Traders", reloaded["customerName"]!.GetValue<string>());
        Assert.Equal("Invoice Rice", reloaded["items"]![0]!["productName"]!.GetValue<string>());
        Assert.Equal("Sharma Kirana", reloaded["seller"]!["name"]!.GetValue<string>());
        Assert.Equal(100m, reloaded["items"]![0]!["unitPrice"]!.GetValue<decimal>());
        Assert.Equal(236m, reloaded["grandTotal"]!.GetValue<decimal>());

        // Validation: future invoice date, discount adjustment beyond the total.
        var second = await ConfirmedOrderAsync(client, s, quantity: 1);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/v1/orders/{Id(second, "orderId")}/invoices",
            new { invoiceDate = s.Today.AddDays(1) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/v1/orders/{Id(second, "orderId")}/invoices",
            new { adjustments = new[] { new { adjustmentType = "discount", description = "Too much", amount = 500m } } })).StatusCode);
        var draft = await ReadAsync(await client.PostAsJsonAsync("/api/v1/orders", OrderRequest(s, 1)), HttpStatusCode.Created);
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/orders/{Id(draft, "orderId")}/invoices", new { }), "order_not_invoiceable");
    }

    [Fact]
    public async Task PdfIsGeneratedStoredPrivatelyAndRegeneratedWhenPaymentsChange()
    {
        var s = await SetupAsync("inv-pdf");
        using var client = fixture.Client(s.Owner.Token);
        await ReadAsync(await client.PostAsync($"/api/v1/shops/{s.Owner.ShopId}/logo",
            ApiTestFiles.File(ShopTestData.Png, "logo.png", "image/png")), HttpStatusCode.OK);
        var order = await ConfirmedOrderAsync(client, s, quantity: 3);
        var invoice = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{Id(order, "orderId")}/invoices", new { }), HttpStatusCode.Created);
        var invoiceId = Id(invoice, "invoiceId");

        using var download = await client.GetAsync($"/api/v1/invoices/{invoiceId}/pdf");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("application/pdf", download.Content.Headers.ContentType!.MediaType);
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Contains(invoice["invoiceNumber"]!.GetValue<string>(), download.Content.Headers.ContentDisposition.FileNameStar ?? download.Content.Headers.ContentDisposition.FileName!, StringComparison.Ordinal);
        var bytes = await download.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));

        using var preview = await client.GetAsync($"/api/v1/invoices/{invoiceId}/pdf?inline=true");
        Assert.Equal("inline", preview.Content.Headers.ContentDisposition!.DispositionType);

        var firstKey = await Scalar<string>($"SELECT pdf_storage_key FROM invoices WHERE invoice_id = '{invoiceId}'");
        Assert.StartsWith($"private/tenants/{s.Owner.TenantId:D}/shops/{s.Owner.ShopId:D}/invoices/{invoiceId:D}/v1-", firstKey, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(fixture.StorageRoot, firstKey)));
        // The stored copy is reused while nothing printed has changed.
        using (var again = await client.GetAsync($"/api/v1/invoices/{invoiceId}/pdf")) Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(firstKey, await Scalar<string>($"SELECT pdf_storage_key FROM invoices WHERE invoice_id = '{invoiceId}'"));
        // Private documents are never served by the public media path.
        using var anonymous = fixture.Client();
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync("/media/" + firstKey)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"/api/v1/invoices/{invoiceId}/pdf")).StatusCode);

        // A payment changes the printed balance: the next download renders and stores version 2; version 1 is kept.
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/payments",
            new { paymentMethodId = await MethodAsync(client, "cash"), amount = 50m }), HttpStatusCode.Created);
        using (var afterPayment = await client.GetAsync($"/api/v1/invoices/{invoiceId}/pdf")) Assert.Equal(HttpStatusCode.OK, afterPayment.StatusCode);
        var secondKey = await Scalar<string>($"SELECT pdf_storage_key FROM invoices WHERE invoice_id = '{invoiceId}'");
        Assert.Contains("/v2-", secondKey, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(fixture.StorageRoot, firstKey)));
    }

    [Fact]
    public async Task PaymentsUpdateBalancesAndStatusesAndCanBeReversed()
    {
        var s = await SetupAsync("inv-pay");
        using var client = fixture.Client(s.Owner.Token);
        var order = await ConfirmedOrderAsync(client, s, quantity: 2);
        var orderId = Id(order, "orderId");
        var invoice = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{orderId}/invoices", new { }), HttpStatusCode.Created);
        var invoiceId = Id(invoice, "invoiceId");
        Assert.Equal(210m, invoice["grandTotal"]!.GetValue<decimal>());
        var cash = await MethodAsync(client, "cash");
        var upi = await MethodAsync(client, "upi");

        // UPI needs a reference; amounts must be positive with paise precision.
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/payments", new { paymentMethodId = upi, amount = 10m })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/payments", new { paymentMethodId = cash, amount = 10.001m })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/payments", new { paymentMethodId = cash, amount = 10m, paymentDate = s.Today.AddDays(1) })).StatusCode);

        // Partial, then a second partial payment.
        var first = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/payments",
            new { paymentMethodId = cash, amount = 100m, notes = "Counter" }), HttpStatusCode.Created);
        Assert.Equal("PAY-000001", first["paymentNumber"]!.GetValue<string>());
        await AssertInvoice(client, invoiceId, "partially_paid", paid: 100m, outstanding: 110m);
        Assert.Equal("partially_paid", (await GetAsync(client, $"/api/v1/orders/{orderId}"))["paymentStatus"]!.GetValue<string>());
        var second = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/payments",
            new { paymentMethodId = upi, amount = 36m, referenceNumber = "UTR-001" }), HttpStatusCode.Created);
        await AssertInvoice(client, invoiceId, "partially_paid", paid: 136m, outstanding: 74m);

        // More than outstanding is refused (no silent advance) and changes nothing.
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/payments", new { paymentMethodId = cash, amount = 74.01m }), "payment_exceeds_outstanding");
        await AssertInvoice(client, invoiceId, "partially_paid", paid: 136m, outstanding: 74m);

        // Exact remainder settles the invoice and the order.
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/payments", new { paymentMethodId = cash, amount = 74m }), HttpStatusCode.Created);
        await AssertInvoice(client, invoiceId, "paid", paid: 210m, outstanding: 0m);
        Assert.Equal("paid", (await GetAsync(client, $"/api/v1/orders/{orderId}"))["paymentStatus"]!.GetValue<string>());
        var detail = await GetAsync(client, $"/api/v1/invoices/{invoiceId}");
        Assert.Equal(3, detail["payments"]!.AsArray().Count);
        Assert.Equal(["unpaid", "partially_paid", "partially_paid", "paid"],
            detail["history"]!.AsArray().Select(x => x!["newPaymentStatus"]!.GetValue<string>()));

        // Reversing one allocation returns the money to the payment's advance balance.
        var secondId = Id(second, "paymentId");
        var allocationId = Id(second["allocations"]![0]!, "paymentAllocationId");
        var reversed = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/payments/{secondId}/allocations/{allocationId}/reverse",
            new { reason = "Allocated to wrong invoice" }), HttpStatusCode.OK);
        Assert.Equal(0m, reversed["allocatedAmount"]!.GetValue<decimal>());
        Assert.Equal(36m, reversed["unallocatedAmount"]!.GetValue<decimal>());
        Assert.Equal(2, reversed["allocations"]!.AsArray().Count);
        Assert.Equal(-36m, reversed["allocations"]![1]!["amount"]!.GetValue<decimal>());
        await AssertInvoice(client, invoiceId, "partially_paid", paid: 174m, outstanding: 36m);
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/payments/{secondId}/allocations/{allocationId}/reverse", new { reason = "again" }), "allocation_already_reversed");
        Assert.Equal(36m, (await GetAsync(client, $"/api/v1/customers/{s.CustomerId}/outstanding"))["advanceBalance"]!.GetValue<decimal>());

        // ... and can be allocated again.
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/payments/{secondId}/allocations", new { invoiceId, amount = 36.01m }), "allocation_exceeds_unallocated");
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/payments/{secondId}/allocations", new { invoiceId, amount = 36m }), HttpStatusCode.OK);
        await AssertInvoice(client, invoiceId, "paid", paid: 210m, outstanding: 0m);

        // A cancelled invoice must have no payments; reversing whole payments releases them.
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/cancel", new { reason = "Wrong customer" }), "invoice_has_payments");
        var payments = await GetAsync(client, $"/api/v1/payments?invoiceId={invoiceId}");
        Assert.Equal(3, payments["totalCount"]!.GetValue<int>());
        foreach (var payment in payments["items"]!.AsArray())
        {
            var result = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/payments/{Id(payment!, "paymentId")}/reverse", new { reason = "Cheque bounced" }), HttpStatusCode.OK);
            Assert.Equal("reversed", result["status"]!.GetValue<string>());
        }
        await AssertInvoice(client, invoiceId, "unpaid", paid: 0m, outstanding: 210m);
        Assert.Equal("unpaid", (await GetAsync(client, $"/api/v1/orders/{orderId}"))["paymentStatus"]!.GetValue<string>());
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/payments/{secondId}/reverse", new { reason = "again" }), "payment_already_reversed");
        Assert.Equal(0m, (await GetAsync(client, $"/api/v1/customers/{s.CustomerId}/outstanding"))["advanceBalance"]!.GetValue<decimal>());

        var cancelled = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/cancel", new { reason = "Wrong customer" }), HttpStatusCode.OK);
        Assert.Equal("cancelled", cancelled["status"]!.GetValue<string>());
        Assert.Equal("cancelled", cancelled["paymentStatus"]!.GetValue<string>());
        Assert.Equal("Wrong customer", cancelled["cancellationReason"]!.GetValue<string>());
        Assert.Equal(0m, cancelled["outstandingAmount"]!.GetValue<decimal>());
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/payments", new { paymentMethodId = cash, amount = 1m }), "invoice_cancelled");
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/cancel", new { reason = "again" }), "invoice_already_cancelled");

        // The cancelled number is kept; the order can be invoiced again with the next number.
        var reissued = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{orderId}/invoices", new { }), HttpStatusCode.Created);
        Assert.EndsWith("2-" + (FinancialYearStart(s.Today) % 100).ToString("00", CultureInfo.InvariantCulture), reissued["invoiceNumber"]!.GetValue<string>(), StringComparison.Ordinal);
        var orderInvoices = await GetArrayAsync(client, $"/api/v1/orders/{orderId}/invoices");
        Assert.Equal(["cancelled", "issued"], orderInvoices.Select(x => x!["status"]!.GetValue<string>()));
    }

    [Fact]
    public async Task AdvancePaymentsNeedExplicitConsentAndCanBeAllocatedLater()
    {
        var s = await SetupAsync("inv-advance");
        using var client = fixture.Client(s.Owner.Token);
        var cash = await MethodAsync(client, "cash");
        var a = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{Id(await ConfirmedOrderAsync(client, s, 1), "orderId")}/invoices", new { }), HttpStatusCode.Created);
        var b = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{Id(await ConfirmedOrderAsync(client, s, 2), "orderId")}/invoices", new { }), HttpStatusCode.Created);
        Assert.Equal(105m, a["grandTotal"]!.GetValue<decimal>());

        // Over-allocating, or leaving money unallocated without consent, is refused.
        await ExpectConflict(client.PostAsJsonAsync("/api/v1/payments", new
        {
            customerId = s.CustomerId, paymentMethodId = cash, amount = 500m,
            allocations = new[] { new { invoiceId = Id(a, "invoiceId"), amount = 105m } },
        }), "unallocated_requires_advance");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/payments", new
        {
            customerId = s.CustomerId, paymentMethodId = cash, amount = 100m,
            allocations = new[] { new { invoiceId = Id(a, "invoiceId"), amount = 105m } },
        })).StatusCode);

        // One payment settles invoice A and part of B; the rest is an explicit advance.
        var payment = await ReadAsync(await client.PostAsJsonAsync("/api/v1/payments", new
        {
            customerId = s.CustomerId, paymentMethodId = cash, amount = 500m, allowAdvance = true,
            allocations = new[]
            {
                new { invoiceId = Id(a, "invoiceId"), amount = 105m },
                new { invoiceId = Id(b, "invoiceId"), amount = 100m },
            },
        }), HttpStatusCode.Created);
        Assert.True(payment["isAdvance"]!.GetValue<bool>());
        Assert.Equal(205m, payment["allocatedAmount"]!.GetValue<decimal>());
        Assert.Equal(295m, payment["unallocatedAmount"]!.GetValue<decimal>());
        await AssertInvoice(client, Id(a, "invoiceId"), "paid", 105m, 0m);
        await AssertInvoice(client, Id(b, "invoiceId"), "partially_paid", 100m, 110m);

        var balance = await GetAsync(client, $"/api/v1/customers/{s.CustomerId}/outstanding");
        Assert.Equal(315m, balance["totalInvoiced"]!.GetValue<decimal>());
        Assert.Equal(205m, balance["totalPaid"]!.GetValue<decimal>());
        Assert.Equal(110m, balance["outstanding"]!.GetValue<decimal>());
        Assert.Equal(295m, balance["advanceBalance"]!.GetValue<decimal>());
        Assert.Equal(-185m, balance["netBalance"]!.GetValue<decimal>());
        Assert.Equal(1, balance["openInvoiceCount"]!.GetValue<int>());

        // Allocation cannot exceed the invoice's outstanding amount; the advance then settles B.
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/payments/{Id(payment, "paymentId")}/allocations",
            new { invoiceId = Id(b, "invoiceId"), amount = 111m }), "payment_exceeds_outstanding");
        var allocated = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/payments/{Id(payment, "paymentId")}/allocations",
            new { invoiceId = Id(b, "invoiceId"), amount = 110m }), HttpStatusCode.OK);
        Assert.Equal(185m, allocated["unallocatedAmount"]!.GetValue<decimal>());
        await AssertInvoice(client, Id(b, "invoiceId"), "paid", 210m, 0m);

        // A pure advance (no invoice yet) is allowed only when asked for.
        await ExpectConflict(client.PostAsJsonAsync("/api/v1/payments", new { customerId = s.CustomerId, paymentMethodId = cash, amount = 50m }), "unallocated_requires_advance");
        var advance = await ReadAsync(await client.PostAsJsonAsync("/api/v1/payments",
            new { customerId = s.CustomerId, paymentMethodId = cash, amount = 50m, allowAdvance = true, notes = "Advance for next order" }), HttpStatusCode.Created);
        Assert.Equal(50m, advance["unallocatedAmount"]!.GetValue<decimal>());

        var summary = await GetAsync(client, $"/api/v1/customers/{s.CustomerId}/payment-summary");
        Assert.Equal(235m, summary["balance"]!["advanceBalance"]!.GetValue<decimal>());
        Assert.Empty(summary["openInvoices"]!.AsArray());
        Assert.Equal(2, summary["advancePayments"]!.AsArray().Count);
        Assert.Equal(2, summary["recentPayments"]!.AsArray().Count);

        // Payments cannot settle another customer's invoice.
        var other = await CreateCustomerAsync(client, "Other Buyer", "+919811100099");
        await ExpectConflict(client.PostAsJsonAsync("/api/v1/payments", new
        {
            customerId = other, paymentMethodId = cash, amount = 10m,
            allocations = new[] { new { invoiceId = Id(a, "invoiceId"), amount = 10m } },
        }), "invoice_customer_mismatch");

        // Custom payment methods; at least one method stays active.
        var cheque = await ReadAsync(await client.PostAsJsonAsync("/api/v1/payment-methods",
            new { methodCode = "wallet", methodName = "Paytm wallet", requiresReference = true, sortOrder = 60 }), HttpStatusCode.Created);
        await ExpectConflict(client.PostAsJsonAsync("/api/v1/payment-methods", new { methodCode = "wallet", methodName = "Again" }), "duplicate_payment_method");
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/payment-methods/{Id(cheque, "paymentMethodId")}",
            new { methodName = "Paytm", requiresReference = true, isActive = false, sortOrder = 60 }), HttpStatusCode.OK);
        await ExpectConflict(client.PostAsJsonAsync("/api/v1/payments", new
        {
            customerId = s.CustomerId, paymentMethodId = Id(cheque, "paymentMethodId"), amount = 5m, referenceNumber = "W1", allowAdvance = true,
        }), "payment_method_inactive");
        Assert.Equal(5, (await GetArrayAsync(client, "/api/v1/payment-methods")).Count);
        Assert.Equal(6, (await GetArrayAsync(client, "/api/v1/payment-methods?includeInactive=true")).Count);
    }

    [Fact]
    public async Task BulkOrdersAreInvoicedByFulfilledQuantityExactlyOnce()
    {
        var s = await SetupAsync("inv-bulk", allowPartialFulfillment: true);
        using var client = fixture.Client(s.Owner.Token);
        var draft = await ReadAsync(await client.PostAsJsonAsync("/api/v1/bulk-orders", OrderRequest(s, 10)), HttpStatusCode.Created);
        var orderId = Id(draft["order"]!, "orderId");
        var itemId = Id(draft["order"]!["items"]![0]!, "orderItemId");
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{orderId}/submit", new { }), HttpStatusCode.OK);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{orderId}/confirm", new { }), HttpStatusCode.OK);

        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/orders/{orderId}/invoices", new { }), "bulk_order_requires_fulfillment_invoice");
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/bulk-orders/{orderId}/invoices", new { }), "nothing_to_invoice");

        var first = await FulfillAsync(client, orderId, itemId, planned: 5, fulfilled: 4);
        var invoice1 = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/bulk-orders/{orderId}/invoices", new { }), HttpStatusCode.Created);
        Assert.Equal("fulfillment", invoice1["invoiceType"]!.GetValue<string>());
        var line = invoice1["items"]![0]!;
        Assert.Equal(4m, line["quantity"]!.GetValue<decimal>());
        Assert.Equal(first, Id(line, "orderFulfillmentId"));
        // 4 x 100.00 exclusive at the fulfillment's 5% snapshot: taxable 400, CGST 10, SGST 10, total 420.
        Assert.Equal(400m, line["taxableAmount"]!.GetValue<decimal>());
        Assert.Equal(10m, line["cgstAmount"]!.GetValue<decimal>());
        Assert.Equal(10m, line["sgstAmount"]!.GetValue<decimal>());
        Assert.Equal(420m, invoice1["grandTotal"]!.GetValue<decimal>());
        Assert.Equal(4m, line["taxSnapshot"]!["quantity"]!.GetValue<decimal>());
        Assert.Equal("ORDER5", line["taxSnapshot"]!["rateCode"]!.GetValue<string>());

        // The same fulfilled quantity is never invoiced twice, and an invoiced fulfillment cannot be cancelled.
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/bulk-orders/{orderId}/invoices", new { }), "nothing_to_invoice");
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/bulk-orders/{orderId}/invoices", new { fulfillmentIds = new[] { first } }), "nothing_to_invoice");
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/bulk-orders/{orderId}/fulfillments/{first}/cancel", new { reason = "Mistake" }), "fulfillment_invoiced");

        // Two concurrent requests for the next fulfillment: exactly one invoice is issued.
        var secondFulfillment = await FulfillAsync(client, orderId, itemId, planned: 6, fulfilled: 6);
        var concurrent = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            client.PostAsJsonAsync($"/api/v1/bulk-orders/{orderId}/invoices", new { fulfillmentIds = new[] { secondFulfillment } })));
        Assert.Single(concurrent, x => x.StatusCode == HttpStatusCode.Created);
        Assert.Single(concurrent, x => x.StatusCode == HttpStatusCode.Conflict);
        foreach (var response in concurrent) response.Dispose();

        var preview = await GetAsync(client, $"/api/v1/orders/{orderId}/invoiceable");
        Assert.False(preview["canInvoice"]!.GetValue<bool>());
        Assert.Equal("nothing_to_invoice", preview["blockedCode"]!.GetValue<string>());
        var invoices = await GetArrayAsync(client, $"/api/v1/orders/{orderId}/invoices");
        Assert.Equal(2, invoices.Count);
        Assert.Equal(1050m, invoices.Sum(x => x!["grandTotal"]!.GetValue<decimal>()));
        Assert.Equal(10m, await Scalar<decimal>($"SELECT sum(quantity) FROM invoice_items WHERE order_id = '{orderId}'"));

        // Paying both invoices marks the fully invoiced bulk order paid.
        var cash = await MethodAsync(client, "cash");
        foreach (var invoice in invoices)
            await ReadAsync(await client.PostAsJsonAsync($"/api/v1/invoices/{Id(invoice!, "invoiceId")}/payments",
                new { paymentMethodId = cash, amount = invoice!["grandTotal"]!.GetValue<decimal>() }), HttpStatusCode.Created);
        Assert.Equal("paid", (await GetAsync(client, $"/api/v1/orders/{orderId}"))["paymentStatus"]!.GetValue<string>());

        // The database itself refuses an invoice line beyond the fulfilled quantity.
        var invoiceId = Id(invoice1, "invoiceId");
        var fulfillmentItemId = await Scalar<Guid>($"SELECT order_fulfillment_item_id FROM order_fulfillment_items WHERE order_fulfillment_id = '{first}'");
        var exception = await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(
            $"INSERT INTO invoice_items (invoice_item_id, tenant_id, shop_id, invoice_id, order_id, order_item_id, order_fulfillment_id, order_fulfillment_item_id, line_number, product_id, product_sku_id, product_name_snapshot, sku_code_snapshot, unit_name_snapshot, quantity, base_unit_price, unit_price, discount_amount, taxable_amount, gst_rate, is_tax_exempt, price_mode, cgst_amount, sgst_amount, igst_amount, tax_amount, final_line_amount, created_at) " +
            $"VALUES (gen_random_uuid(), '{s.Owner.TenantId}', '{s.Owner.ShopId}', '{invoiceId}', '{orderId}', '{itemId}', '{first}', '{fulfillmentItemId}', 9, '{s.ProductId}', '{s.SkuId}', 'x', 'x', 'x', 1, 100, 100, 0, 100, 0, false, 'exclusive', 0, 0, 0, 0, 100, now())"));
        Assert.StartsWith("invoice_quantity_exceeded", exception.MessageText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConcurrentInvoicesGetDistinctSequentialNumbersAndNumberingIsConfigurable()
    {
        var s = await SetupAsync("inv-number");
        using var client = fixture.Client(s.Owner.Token);
        var suffix = (FinancialYearStart(s.Today) % 100).ToString("00", CultureInfo.InvariantCulture);
        var orders = new List<Guid>();
        for (var i = 0; i < 8; i++) orders.Add(Id(await ConfirmedOrderAsync(client, s, 1), "orderId"));

        var issued = await Task.WhenAll(orders.Select(async orderId =>
            await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{orderId}/invoices", new { }), HttpStatusCode.Created)));
        var numbers = issued.Select(x => x["invoiceNumber"]!.GetValue<string>()).ToList();
        Assert.Equal(Enumerable.Range(1, 8).Select(n => $"INV-{n}-{suffix}").Order(StringComparer.Ordinal),
            numbers.Order(StringComparer.Ordinal));

        var numbering = await GetAsync(client, "/api/v1/invoice-numbering");
        Assert.Equal(9, numbering["nextNumber"]!.GetValue<long>());
        Assert.Equal($"INV-9-{suffix}", numbering["nextInvoiceNumber"]!.GetValue<string>());

        // Manual reset needs a reason, may only move forward past issued numbers, and is audited.
        await ExpectConflict(client.PostAsJsonAsync("/api/v1/invoice-numbering/reset", new { nextNumber = 8, reason = "Typo" }), "sequence_reset_conflict");
        var reset = await ReadAsync(await client.PostAsJsonAsync("/api/v1/invoice-numbering/reset", new { nextNumber = 1000, reason = "Continue from the old billing book" }), HttpStatusCode.OK);
        Assert.Equal($"INV-1000-{suffix}", reset["nextInvoiceNumber"]!.GetValue<string>());
        var next = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{Id(await ConfirmedOrderAsync(client, s, 1), "orderId")}/invoices", new { }), HttpStatusCode.Created);
        Assert.Equal($"INV-1000-{suffix}", next["invoiceNumber"]!.GetValue<string>());

        // Changing the format: numbers restarting every year must carry a financial-year suffix.
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/v1/invoice-numbering", Numbering("none", reset: true))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/v1/invoice-numbering", Numbering("fy_full", reset: true) with { reason = "" })).StatusCode);
        var updated = await ReadAsync(await client.PutAsJsonAsync("/api/v1/invoice-numbering", Numbering("fy_full", reset: true)), HttpStatusCode.OK);
        var label = $"{FinancialYearStart(s.Today)}-{(FinancialYearStart(s.Today) + 1) % 100:00}";
        Assert.Equal($"SK/01001/{label}", updated["nextInvoiceNumber"]!.GetValue<string>());
        Assert.Equal(["settings_updated", "sequence_reset"], updated["audit"]!.AsArray().Select(x => x!["action"]!.GetValue<string>()));
        var formatted = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{Id(await ConfirmedOrderAsync(client, s, 1), "orderId")}/invoices", new { }), HttpStatusCode.Created);
        Assert.Equal($"SK/01001/{label}", formatted["invoiceNumber"]!.GetValue<string>());

        // Only authorized users may change numbering; a duplicate number is impossible in the database.
        var cashier = await fixture.CreateUserAsync("inv-cashier");
        await fixture.AddMemberAsync(s.Owner.TenantId, cashier.UserId, "cashier");
        using var cashierClient = fixture.Client(fixture.Token(cashier, s.Owner.TenantId, s.Owner.ShopId));
        Assert.Equal(HttpStatusCode.Forbidden, (await cashierClient.PostAsJsonAsync("/api/v1/invoice-numbering/reset", new { nextNumber = 5000, reason = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashierClient.PutAsJsonAsync("/api/v1/invoice-numbering", Numbering("fy_full", reset: true))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cashierClient.GetAsync("/api/v1/invoice-numbering")).StatusCode);
        var duplicate = await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(
            $"UPDATE invoices SET invoice_number = '{numbers[0]}' WHERE invoice_id = '{Id(next, "invoiceId")}'"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, duplicate.SqlState);
    }

    [Fact]
    public async Task ListsFiltersOverdueStatusAndReceivablesReports()
    {
        var s = await SetupAsync("inv-list");
        using var client = fixture.Client(s.Owner.Token);
        var a = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{Id(await ConfirmedOrderAsync(client, s, 1), "orderId")}/invoices", new { paymentTermsDays = 0 }), HttpStatusCode.Created);
        var b = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{Id(await ConfirmedOrderAsync(client, s, 2), "orderId")}/invoices", new { paymentTermsDays = 30 }), HttpStatusCode.Created);
        Assert.Equal("Due on receipt", a["paymentTerms"]!.GetValue<string>());

        // Backdate invoice A by 40 days (test-only: the issued-invoice guard is bypassed for this session).
        var past = s.Today.AddDays(-40).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var due = s.Today.AddDays(-10).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        await ApiTestFixture.ExecuteAsync($"SET session_replication_role = replica; UPDATE invoices SET invoice_date = '{past}', due_date = '{due}', payment_terms_days = 30 WHERE invoice_id = '{Id(a, "invoiceId")}'; SET session_replication_role = origin;");

        var detail = await GetAsync(client, $"/api/v1/invoices/{Id(a, "invoiceId")}");
        Assert.Equal("overdue", detail["paymentStatus"]!.GetValue<string>());
        Assert.True(detail["isOverdue"]!.GetValue<bool>());
        Assert.Equal(10, detail["daysOverdue"]!.GetValue<int>());

        var overdue = await GetAsync(client, "/api/v1/invoices?paymentStatus=overdue");
        Assert.Equal(Id(a, "invoiceId"), Id(Assert.Single(overdue["items"]!.AsArray())!, "invoiceId"));
        var unpaid = await GetAsync(client, "/api/v1/invoices?paymentStatus=unpaid");
        Assert.Equal(Id(b, "invoiceId"), Id(Assert.Single(unpaid["items"]!.AsArray())!, "invoiceId"));

        // A partial payment keeps it overdue; filters by number, customer, dates and due dates.
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/invoices/{Id(a, "invoiceId")}/payments",
            new { paymentMethodId = await MethodAsync(client, "cash"), amount = 18m }), HttpStatusCode.Created);
        Assert.Equal("overdue", (await GetAsync(client, $"/api/v1/invoices/{Id(a, "invoiceId")}"))["paymentStatus"]!.GetValue<string>());
        var all = await GetAsync(client, "/api/v1/invoices?pageSize=1");
        Assert.Equal(2, all["totalCount"]!.GetValue<int>());
        Assert.Equal(2, all["totalPages"]!.GetValue<int>());
        Assert.Single(all["items"]!.AsArray());
        Assert.Equal(315m, all["totals"]!["grandTotal"]!.GetValue<decimal>());
        Assert.Equal(18m, all["totals"]!["amountPaid"]!.GetValue<decimal>());
        Assert.Equal(297m, all["totals"]!["outstandingAmount"]!.GetValue<decimal>());
        Assert.Equal(1, (await GetAsync(client, $"/api/v1/invoices?invoiceNumber={Uri.EscapeDataString(a["invoiceNumber"]!.GetValue<string>())}"))["totalCount"]!.GetValue<int>());
        Assert.Equal(2, (await GetAsync(client, "/api/v1/invoices?customer=asha"))["totalCount"]!.GetValue<int>());
        Assert.Equal(0, (await GetAsync(client, "/api/v1/invoices?customer=nobody"))["totalCount"]!.GetValue<int>());
        Assert.Equal(1, (await GetAsync(client, $"/api/v1/invoices?fromDate={s.Today:yyyy-MM-dd}&toDate={s.Today:yyyy-MM-dd}"))["totalCount"]!.GetValue<int>());
        Assert.Equal(1, (await GetAsync(client, $"/api/v1/invoices?dueTo={s.Today:yyyy-MM-dd}"))["totalCount"]!.GetValue<int>());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/invoices?paymentStatus=lost")).StatusCode);

        var outstanding = await GetAsync(client, "/api/v1/receivables/outstanding-invoices");
        Assert.Equal(Id(a, "invoiceId"), Id(outstanding["items"]![0]!, "invoiceId")); // sorted by due date
        Assert.Equal(297m, outstanding["totals"]!["outstandingAmount"]!.GetValue<decimal>());
        var ageing = outstanding["ageing"]!.AsArray().ToDictionary(x => x!["bucket"]!.GetValue<string>(), x => x!["amount"]!.GetValue<decimal>());
        Assert.Equal(87m, ageing["1_30"]);
        Assert.Equal(210m, ageing["current"]);
        Assert.Equal(1, (await GetAsync(client, "/api/v1/receivables/outstanding-invoices?overdueOnly=true"))["totalCount"]!.GetValue<int>());

        var customers = await GetAsync(client, "/api/v1/receivables/customers");
        var row = Assert.Single(customers["items"]!.AsArray())!;
        Assert.Equal(297m, row["outstanding"]!.GetValue<decimal>());
        Assert.Equal(87m, row["overdueAmount"]!.GetValue<decimal>());
        Assert.Equal(2, row["openInvoiceCount"]!.GetValue<int>());
        Assert.Equal(due, row["oldestDueDate"]!.GetValue<string>());
    }

    [Fact]
    public async Task BillingIsIsolatedByTenantShopAndPermissionAndRecordsCannotBeRewritten()
    {
        var s = await SetupAsync("inv-iso");
        using var client = fixture.Client(s.Owner.Token);
        var invoice = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{Id(await ConfirmedOrderAsync(client, s, 1), "orderId")}/invoices", new { }), HttpStatusCode.Created);
        var invoiceId = Id(invoice, "invoiceId");
        var payment = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/payments",
            new { paymentMethodId = await MethodAsync(client, "cash"), amount = 10m }), HttpStatusCode.Created);
        var paymentId = Id(payment, "paymentId");

        // Another business sees nothing.
        var other = await fixture.OnboardAsync("inv-iso-other");
        using var otherClient = fixture.Client(other.Token);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync($"/api/v1/invoices/{invoiceId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync($"/api/v1/invoices/{invoiceId}/pdf")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync($"/api/v1/payments/{paymentId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/payments",
            new { paymentMethodId = await MethodAsync(otherClient, "cash"), amount = 1m })).StatusCode);
        Assert.Equal(0, (await GetAsync(otherClient, "/api/v1/invoices"))["totalCount"]!.GetValue<int>());

        // Another shop of the same business sees nothing either.
        var secondShop = await ReadAsync(await client.PostAsJsonAsync("/api/v1/shops", ShopTestData.Create(shopName: "Second Shop", mobile: "9876543299")), HttpStatusCode.Created);
        using var shopClient = fixture.Client(fixture.Token(s.Owner.Owner, s.Owner.TenantId, Id(secondShop, "shopId")));
        Assert.Equal(HttpStatusCode.NotFound, (await shopClient.GetAsync($"/api/v1/invoices/{invoiceId}")).StatusCode);
        Assert.Equal(0, (await GetAsync(shopClient, "/api/v1/payments"))["totalCount"]!.GetValue<int>());

        // Cashiers can invoice and take payments but not cancel invoices or reverse payments; sales staff cannot invoice.
        var cashier = await fixture.CreateUserAsync("inv-iso-cashier");
        await fixture.AddMemberAsync(s.Owner.TenantId, cashier.UserId, "cashier");
        using var cashierClient = fixture.Client(fixture.Token(cashier, s.Owner.TenantId, s.Owner.ShopId));
        Assert.Equal(HttpStatusCode.OK, (await cashierClient.GetAsync($"/api/v1/invoices/{invoiceId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await cashierClient.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/payments",
            new { paymentMethodId = await MethodAsync(cashierClient, "cash"), amount = 1m })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashierClient.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/cancel", new { reason = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashierClient.PostAsJsonAsync($"/api/v1/payments/{paymentId}/reverse", new { reason = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashierClient.PostAsJsonAsync("/api/v1/payment-methods", new { methodCode = "barter", methodName = "Barter" })).StatusCode);
        var sales = await fixture.CreateUserAsync("inv-iso-sales");
        await fixture.AddMemberAsync(s.Owner.TenantId, sales.UserId, "sales_staff");
        using var salesClient = fixture.Client(fixture.Token(sales, s.Owner.TenantId, s.Owner.ShopId));
        Assert.Equal(HttpStatusCode.Forbidden, (await salesClient.GetAsync("/api/v1/invoices")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await salesClient.PostAsJsonAsync($"/api/v1/orders/{Id(await ConfirmedOrderAsync(client, s, 1), "orderId")}/invoices", new { })).StatusCode);

        // Row-level security: the application role sees no rows of another tenant.
        await using (var app = new NpgsqlConnection(ApiTestFixture.AppConnectionString))
        {
            await app.OpenAsync();
            await using var tx = await app.BeginTransactionAsync();
            await new NpgsqlCommand($"SELECT set_config('app.current_tenant_id','{other.TenantId}',true)", app, tx).ExecuteNonQueryAsync();
            foreach (var table in new[] { "invoices", "invoice_items", "invoice_adjustments", "invoice_status_history", "invoice_number_settings",
                         "document_number_sequences", "payments", "payment_allocations", "payment_methods" })
                Assert.Equal(0L, await new NpgsqlCommand($"SELECT count(*) FROM {table} WHERE tenant_id = '{s.Owner.TenantId}'", app, tx).ExecuteScalarAsync());
        }

        // Financial records cannot be deleted or rewritten, even directly in the database.
        async Task<string> Fails(string sql) => (await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(sql))).SqlState;
        Assert.Equal(PostgresErrorCodes.RestrictViolation, await Fails($"DELETE FROM invoices WHERE invoice_id = '{invoiceId}'"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, await Fails($"UPDATE invoices SET grand_total = 1, outstanding_amount = 1 - amount_paid WHERE invoice_id = '{invoiceId}'"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, await Fails($"UPDATE invoice_items SET unit_price = 1 WHERE invoice_id = '{invoiceId}'"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, await Fails($"DELETE FROM invoice_status_history WHERE invoice_id = '{invoiceId}'"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, await Fails($"DELETE FROM payments WHERE payment_id = '{paymentId}'"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, await Fails($"UPDATE payments SET amount = 99 WHERE payment_id = '{paymentId}'"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, await Fails($"UPDATE payment_allocations SET amount = 1 WHERE payment_id = '{paymentId}'"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, await Fails("TRUNCATE payment_allocations"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, await Fails($"UPDATE invoices SET amount_paid = grand_total + 1 WHERE invoice_id = '{invoiceId}'"));
    }

    // ---- helpers ----

    private sealed record Setup(OnboardedOwner Owner, DateOnly Today, Guid CustomerId, Guid ProductId, Guid SkuId, Guid PriceListId);

    /// <summary>
    /// GST on (exclusive, 5% ORDER5, HSN 100630), Rice 1 kg packet at 100.00, customer "Asha Traders" in Maharashtra
    /// (same state as the shop, so CGST + SGST). Prices lock at confirmation; confirmation is not required.
    /// </summary>
    private async Task<Setup> SetupAsync(string label, bool allowPartialFulfillment = false)
    {
        var owner = await fixture.OnboardAsync(label);
        using var client = fixture.Client(owner.Token);
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/shops/{owner.ShopId}/settings", new
        {
            general = new { displayName = "Sharma Kirana", defaultLanguage = "en", timeZone = "Asia/Kolkata", dateFormat = "dd-MM-yyyy", currencyCode = "INR" },
            billing = new { invoiceFooterText = "Thank you for your business", invoiceTermsText = "Goods once sold are not taken back.", invoicePaymentInstructions = "UPI: sharma@upi", showLogoOnInvoice = true, defaultPaymentTermsDays = 7 },
            tax = new { gstEnabled = true, gstCalculationMode = "exclusive", businessGstin = "27AAPFU0939F1ZV" },
            orders = new { orderNumberPrefix = "ORD-", priceLockMode = "at_confirmation", requireOwnerConfirmation = true, allowPartialFulfillment },
            inventory = new { inventoryEnabled = false, allowNegativeStock = false },
        }), HttpStatusCode.OK);
        var customerId = await CreateCustomerAsync(client, "Asha Traders", "+919811100001");
        var category = await ReadAsync(await client.PostAsJsonAsync("/api/v1/product-categories", new { categoryName = "Invoice Grains" }), HttpStatusCode.Created);
        var product = await ReadAsync(await client.PostAsJsonAsync("/api/v1/products", new
        {
            productName = "Invoice Rice", productCategoryId = Id(category, "productCategoryId"), baseUnitId = Kg,
        }), HttpStatusCode.Created);
        var productId = Id(product, "productId");
        var packaging = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/products/{productId}/packaging", new
        {
            packagingType = "fixed", sellingUnitId = Packet, packQuantity = 1m, packUnitId = Kg,
        }), HttpStatusCode.Created);
        var sku = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/products/{productId}/skus", new
        {
            productPackagingOptionId = Id(packaging, "productPackagingOptionId"), skuCode = "INV-RICE-1KG",
        }), HttpStatusCode.Created);
        var skuId = Id(sku, "productSkuId");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata")).DateTime);
        var rate = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/shops/{owner.ShopId}/gst/rates", new
        {
            rateCode = "ORDER5", rateName = "Five", ratePercentage = 5m, effectiveFrom = today.AddDays(-30), effectiveTo = (DateOnly?)null,
        }), HttpStatusCode.Created);
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/shops/{owner.ShopId}/gst/products/{productId}/configurations", new
        {
            productSkuId = skuId, gstTaxRateId = Id(rate, "gstTaxRateId"), isTaxExempt = false, hsnSacCode = "100630",
        }), HttpStatusCode.OK);
        var priceList = await ReadAsync(await client.PostAsJsonAsync("/api/v1/price-lists", new
        {
            priceListName = "Invoice retail", priceListType = "retail", isDefault = true,
        }), HttpStatusCode.Created);
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/price-lists/{Id(priceList, "priceListId")}/items", new
        {
            productSkuId = skuId, sellingPrice = 100m,
        }), HttpStatusCode.OK);
        return new Setup(owner, today, customerId, productId, skuId, Id(priceList, "priceListId"));
    }

    private static object OrderRequest(Setup s, decimal quantity) => new
    {
        customerId = s.CustomerId,
        fulfillmentType = "collection",
        placeOfSupplyState = "Maharashtra",
        items = new[] { new { productSkuId = s.SkuId, quantity } },
    };

    private static async Task<JsonNode> ConfirmedOrderAsync(HttpClient client, Setup s, decimal quantity)
    {
        var order = await ReadAsync(await client.PostAsJsonAsync("/api/v1/orders", OrderRequest(s, quantity)), HttpStatusCode.Created);
        var orderId = Id(order, "orderId");
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{orderId}/submit", new { }), HttpStatusCode.OK);
        return await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{orderId}/confirm", new { remark = "OK" }), HttpStatusCode.OK);
    }

    private static async Task<Guid> FulfillAsync(HttpClient client, Guid orderId, Guid itemId, decimal planned, decimal fulfilled)
    {
        var fulfillment = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/bulk-orders/{orderId}/fulfillments", new
        {
            fulfillmentType = "collection",
            items = new[] { new { orderItemId = itemId, plannedQuantity = planned } },
        }), HttpStatusCode.OK);
        var id = Id(fulfillment, "orderFulfillmentId");
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/bulk-orders/{orderId}/fulfillments/{id}/record", new
        {
            fulfilledDate = DateOnly.FromDateTime(DateTime.UtcNow),
            items = new[] { new { orderItemId = itemId, fulfilledQuantity = fulfilled } },
        }), HttpStatusCode.OK);
        return id;
    }

    private static async Task<Guid> CreateCustomerAsync(HttpClient client, string name, string mobile) =>
        Id(await ReadAsync(await client.PostAsJsonAsync("/api/v1/customers", new
        {
            customerName = name, mobileNumber = mobile, customerTypeId = RetailType, billingAddressLine1 = "5 Station Road",
            city = "Pune", state = "Maharashtra", country = "India", pinCode = "411002",
        }), HttpStatusCode.Created), "customerId");

    private static async Task<Guid> MethodAsync(HttpClient client, string code) =>
        Id((await GetArrayAsync(client, "/api/v1/payment-methods")).Single(x => x!["methodCode"]!.GetValue<string>() == code)!, "paymentMethodId");

    private static async Task AssertInvoice(HttpClient client, Guid invoiceId, string status, decimal paid, decimal outstanding)
    {
        var invoice = await GetAsync(client, $"/api/v1/invoices/{invoiceId}");
        Assert.Equal(status, invoice["paymentStatus"]!.GetValue<string>());
        Assert.Equal(paid, invoice["amountPaid"]!.GetValue<decimal>());
        Assert.Equal(outstanding, invoice["outstandingAmount"]!.GetValue<decimal>());
    }

    private static async Task ExpectConflict(Task<HttpResponseMessage> request, string code)
    {
        using var response = await request;
        var body = await ReadAsync(response, HttpStatusCode.Conflict);
        Assert.Equal(code, body["code"]!.GetValue<string>());
    }

    private sealed record NumberingRequest(string prefix, int minimumDigits, string suffixMode, string? customSuffix,
        string suffixSeparator, int financialYearStartMonth, bool resetEveryFinancialYear, long startingNumber, string reason);

    private static NumberingRequest Numbering(string suffixMode, bool reset) =>
        new("sk/", 5, suffixMode, null, "/", 4, reset, 1, "New billing book format");

    private static async Task<T> Scalar<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(ApiTestFixture.Connection);
        await connection.OpenAsync();
        return (T)(await new NpgsqlCommand(sql, connection).ExecuteScalarAsync())!;
    }

    private static int FinancialYearStart(DateOnly date) => date.Month >= 4 ? date.Year : date.Year - 1;

    private static Guid Id(JsonNode node, string property) => node[property]!.GetValue<Guid>();
}
#pragma warning restore CA1861
