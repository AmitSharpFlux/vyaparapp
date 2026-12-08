#pragma warning disable CA1861 // inline request payloads in tests
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Npgsql;
using static Vyapar.Infrastructure.IntegrationTests.ApiJson;

namespace Vyapar.Infrastructure.IntegrationTests;

/// <summary>
/// Sales returns, approvals, credit notes, refunds, customer credit, replacements and stock disposition. Prices: Rice 1 kg
/// at 100.00 + 5% GST (CGST 2.5% + SGST 2.5%, exclusive), so one unit is 105.00.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class SalesReturnApiTests(ApiTestFixture fixture)
{
    private static readonly Guid Kg = Guid.Parse("00000000-0000-0000-0000-000000003001");
    private static readonly Guid Packet = Guid.Parse("00000000-0000-0000-0000-000000003008");
    private static readonly Guid RetailType = Guid.Parse("00000000-0000-0000-0000-000000002001");

    [Fact]
    public async Task PartialAndCompleteReturnsNeverExceedTheInvoicedQuantity()
    {
        var s = await SetupAsync("ret-qty");
        using var client = fixture.Client(s.Owner.Token);
        var (invoiceId, lineId, orderId) = await InvoiceAsync(client, s, 3);

        var returnable = await GetAsync(client, $"/api/v1/invoices/{invoiceId}/returnable");
        Assert.Equal(3m, returnable["lines"]![0]!["returnableQuantity"]!.GetValue<decimal>());

        // A partial return takes its share of the line: 1 of 3 units of 315.00.
        var first = await CreateReturnAsync(client, invoiceId, lineId, 1m);
        Assert.Equal("RET-000001", first["returnNumber"]!.GetValue<string>());
        Assert.Equal("draft", first["status"]!.GetValue<string>());
        Assert.Equal(100m, first["taxableAmount"]!.GetValue<decimal>());
        Assert.Equal(2.5m, first["cgstAmount"]!.GetValue<decimal>());
        Assert.Equal(2.5m, first["sgstAmount"]!.GetValue<decimal>());
        Assert.Equal(105m, first["totalAmount"]!.GetValue<decimal>());
        Assert.Equal(3m, first["items"]![0]!["invoicedQuantity"]!.GetValue<decimal>());
        Assert.Contains("submit", first["allowedActions"]!.AsArray().Select(x => x!.GetValue<string>()));

        // Only 2 remain: 3 more is refused, and a line cannot be listed twice.
        await ExpectConflict(client.PostAsJsonAsync("/api/v1/returns", ReturnRequest(invoiceId, lineId, 3m)), "return_quantity_exceeded");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/returns", new
        {
            invoiceId, reasonCode = "damaged",
            items = new[] { new { invoiceItemId = lineId, quantity = 1m }, new { invoiceItemId = lineId, quantity = 1m } },
        })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/returns", new
        {
            invoiceId, reasonCode = "because", items = new[] { new { invoiceItemId = lineId, quantity = 1m } },
        })).StatusCode);

        // The rest is returned through the order and submitted at once; it takes the exact remainder of the line.
        var second = await ReadAsync(await client.PostAsJsonAsync("/api/v1/returns", new
        {
            orderId, reasonCode = "defective", submit = true,
            items = new[] { new { invoiceItemId = lineId, quantity = 2m, condition = "defective" } },
        }), HttpStatusCode.Created);
        Assert.Equal("pending_approval", second["status"]!.GetValue<string>());
        Assert.Equal(210m, second["totalAmount"]!.GetValue<decimal>());
        Assert.Equal(0m, (await GetAsync(client, $"/api/v1/invoices/{invoiceId}/returnable"))["lines"]![0]!["returnableQuantity"]!.GetValue<decimal>());
        await ExpectConflict(client.PostAsJsonAsync("/api/v1/returns", ReturnRequest(invoiceId, lineId, 1m)), "return_quantity_exceeded");

        // Editing the draft is limited by the other return too; a valid edit recalculates the amounts.
        var firstId = Id(first, "salesReturnId");
        await ExpectConflict(client.PutAsJsonAsync($"/api/v1/returns/{firstId}", new
        {
            reasonCode = "damaged", items = new[] { new { invoiceItemId = lineId, quantity = 2m } },
        }), "return_quantity_exceeded");
        var edited = await ReadAsync(await client.PutAsJsonAsync($"/api/v1/returns/{firstId}", new
        {
            reasonCode = "wrong_item", remarks = "Customer bought the wrong pack", items = new[] { new { invoiceItemId = lineId, quantity = 0.5m } },
        }), HttpStatusCode.OK);
        Assert.Equal(52.5m, edited["totalAmount"]!.GetValue<decimal>());
        Assert.Equal("wrong_item", edited["reasonCode"]!.GetValue<string>());

        // Cancelling frees its quantity; a cancelled return is final. Submitted returns cannot be edited.
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/returns/{firstId}/cancel", new { reason = "Customer kept it" }), HttpStatusCode.OK);
        Assert.Equal(1m, (await GetAsync(client, $"/api/v1/invoices/{invoiceId}/returnable"))["lines"]![0]!["returnableQuantity"]!.GetValue<decimal>());
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/returns/{firstId}/submit", new { }), "invalid_return_status");
        await ExpectConflict(client.PutAsJsonAsync($"/api/v1/returns/{Id(second, "salesReturnId")}", new
        {
            reasonCode = "damaged", items = new[] { new { invoiceItemId = lineId, quantity = 1m } },
        }), "invalid_return_status");

        // Lists, filters and the invoice history.
        Assert.Equal(2, (await GetAsync(client, "/api/v1/returns"))["totalCount"]!.GetValue<int>());
        Assert.Equal(1, (await GetAsync(client, "/api/v1/returns?status=pending_approval"))["totalCount"]!.GetValue<int>());
        Assert.Equal(1, (await GetAsync(client, "/api/v1/returns?number=RET-000002"))["totalCount"]!.GetValue<int>());
        Assert.Equal(2, (await GetArrayAsync(client, $"/api/v1/invoices/{invoiceId}/returns")).Count);
        Assert.Equal(2, (await GetAsync(client, $"/api/v1/customers/{s.CustomerId}/returns"))["totalCount"]!.GetValue<int>());

        // The database enforces the quantity limit even without the API: a copied line beyond the invoice is refused.
        var third = await CreateReturnAsync(client, invoiceId, lineId, 1m);
        var error = await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync($"""
            DELETE FROM sales_return_items WHERE sales_return_id = '{Id(third, "salesReturnId")}';
            INSERT INTO sales_return_items SELECT (jsonb_populate_record(NULL::sales_return_items, to_jsonb(x)
                || jsonb_build_object('sales_return_item_id', gen_random_uuid(), 'sales_return_id', '{Id(third, "salesReturnId")}', 'quantity', 2))).*
            FROM sales_return_items x WHERE sales_return_id = '{Id(second, "salesReturnId")}';
            """));
        Assert.StartsWith("return_quantity_exceeded", error.MessageText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApprovalNeedsPermissionRecordsHistoryAndGatesEverySettlement()
    {
        var s = await SetupAsync("ret-approval");
        using var owner = fixture.Client(s.Owner.Token);
        var (invoiceId, lineId, _) = await InvoiceAsync(owner, s, 2);
        var cashier = await fixture.CreateUserAsync("ret-approval-cashier");
        await fixture.AddMemberAsync(s.Owner.TenantId, cashier.UserId, "cashier");
        using var cashierClient = fixture.Client(fixture.Token(cashier, s.Owner.TenantId, s.Owner.ShopId));
        var sales = await fixture.CreateUserAsync("ret-approval-sales");
        await fixture.AddMemberAsync(s.Owner.TenantId, sales.UserId, "sales_staff");
        using var salesClient = fixture.Client(fixture.Token(sales, s.Owner.TenantId, s.Owner.ShopId));

        // Staff create and submit; only approvers may decide; nothing can be settled before approval.
        var created = await ReadAsync(await cashierClient.PostAsJsonAsync("/api/v1/returns", ReturnRequest(invoiceId, lineId, 1m, submit: true)), HttpStatusCode.Created);
        var returnId = Id(created, "salesReturnId");
        Assert.DoesNotContain("approve", created["allowedActions"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.Equal(HttpStatusCode.Forbidden, (await cashierClient.PostAsJsonAsync($"/api/v1/returns/{returnId}/approve", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await salesClient.PostAsJsonAsync($"/api/v1/returns/{returnId}/reject", new { reason = "No" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashierClient.PostAsJsonAsync($"/api/v1/returns/{returnId}/customer-credit", new { amount = 1m })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await salesClient.GetAsync($"/api/v1/returns/{returnId}")).StatusCode);
        await ExpectConflict(owner.PostAsJsonAsync($"/api/v1/returns/{returnId}/refunds", new { amount = 1m, paymentMethodId = await MethodAsync(owner, "cash") }), "invalid_return_status");
        await ExpectConflict(owner.PostAsJsonAsync($"/api/v1/returns/{returnId}/customer-credit", new { amount = 1m }), "invalid_return_status");
        await ExpectConflict(owner.PostAsJsonAsync($"/api/v1/returns/{returnId}/credit-note", new { }), "invalid_return_status");
        await ExpectConflict(owner.PostAsJsonAsync($"/api/v1/returns/{returnId}/stock-dispositions", new
        {
            items = new[] { new { salesReturnItemId = Id(created["items"]![0]!, "salesReturnItemId"), condition = "good", quantity = 1m } },
        }), "invalid_return_status");

        // Rejection needs a reason and is final; it frees the quantity.
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync($"/api/v1/returns/{returnId}/reject", new { reason = "" })).StatusCode);
        var rejected = await ReadAsync(await owner.PostAsJsonAsync($"/api/v1/returns/{returnId}/reject", new { reason = "Seal broken by customer" }), HttpStatusCode.OK);
        Assert.Equal("rejected", rejected["status"]!.GetValue<string>());
        Assert.Equal("Seal broken by customer", rejected["rejectionReason"]!.GetValue<string>());
        Assert.Equal(s.Owner.Owner.UserId, Id(rejected, "rejectedByUserId"));
        Assert.Equal(["created", "submitted", "rejected"], rejected["history"]!.AsArray().Select(x => x!["action"]!.GetValue<string>()));
        Assert.Equal(cashier.UserId, Id(rejected["history"]![0]!, "actedByUserId"));
        Assert.Equal(s.Owner.Owner.UserId, Id(rejected["history"]![2]!, "actedByUserId"));
        await ExpectConflict(owner.PostAsJsonAsync($"/api/v1/returns/{returnId}/approve", new { }), "invalid_return_status");
        Assert.Equal(2m, (await GetAsync(owner, $"/api/v1/invoices/{invoiceId}/returnable"))["lines"]![0]!["returnableQuantity"]!.GetValue<decimal>());

        // A draft cannot be approved until submitted; a manager can approve.
        var draft = await ReadAsync(await salesClient.PostAsJsonAsync("/api/v1/returns", ReturnRequest(invoiceId, lineId, 2m)), HttpStatusCode.Created);
        var draftId = Id(draft, "salesReturnId");
        await ExpectConflict(owner.PostAsJsonAsync($"/api/v1/returns/{draftId}/approve", new { }), "invalid_return_status");
        await ReadAsync(await salesClient.PostAsJsonAsync($"/api/v1/returns/{draftId}/submit", new { remark = "Customer at counter" }), HttpStatusCode.OK);
        var manager = await fixture.CreateUserAsync("ret-approval-manager");
        await fixture.AddMemberAsync(s.Owner.TenantId, manager.UserId, "shop_manager");
        using var managerClient = fixture.Client(fixture.Token(manager, s.Owner.TenantId, s.Owner.ShopId));
        var approved = await ReadAsync(await managerClient.PostAsJsonAsync($"/api/v1/returns/{draftId}/approve", new { remark = "Checked", gstTreatment = "reverse_gst" }), HttpStatusCode.OK);
        Assert.Equal("approved", approved["status"]!.GetValue<string>());
        Assert.Equal(manager.UserId, Id(approved, "approvedByUserId"));
        Assert.NotNull(approved["approvedAt"]!.GetValue<DateTimeOffset?>());
        Assert.Equal("submitted", approved["history"]![1]!["action"]!.GetValue<string>());
        Assert.Equal("Customer at counter", approved["history"]![1]!["remark"]!.GetValue<string>());
        var actions = approved["allowedActions"]!.AsArray().Select(x => x!.GetValue<string>()).ToList();
        Assert.Contains("issue_credit", actions);
        Assert.Contains("refund", actions);
        Assert.DoesNotContain("complete", actions);

        // The database keeps terminal returns frozen and refuses invalid status moves.
        var locked = await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(
            $"UPDATE sales_returns SET status = 'approved' WHERE sales_return_id = '{returnId}'"));
        Assert.StartsWith("sales_return_locked", locked.MessageText, StringComparison.Ordinal);
        var jump = await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(
            $"UPDATE sales_returns SET total_amount = 1, taxable_amount = 1, cgst_amount = 0, sgst_amount = 0, igst_amount = 0, tax_amount = 0 WHERE sales_return_id = '{draftId}'"));
        Assert.StartsWith("sales_return_locked", jump.MessageText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RefundAndCreditSettleTheReturnWithAGstCreditNoteAndStockDisposition()
    {
        var s = await SetupAsync("ret-refund");
        using var client = fixture.Client(s.Owner.Token);
        var (invoiceId, lineId, _) = await InvoiceAsync(client, s, 2);
        var invoiceBefore = await GetAsync(client, $"/api/v1/invoices/{invoiceId}");
        var cash = await MethodAsync(client, "cash");
        var upi = await MethodAsync(client, "upi");
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/invoices/{invoiceId}/payments", new { paymentMethodId = cash, amount = 210m }), HttpStatusCode.Created);
        Assert.DoesNotContain("customer_credit", (await GetArrayAsync(client, "/api/v1/payment-methods")).Select(x => x!["methodCode"]!.GetValue<string>()));

        var returnId = Id(await CreateReturnAsync(client, invoiceId, lineId, 1m, submit: true), "salesReturnId");
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/returns/{returnId}/approve", new { }), HttpStatusCode.OK);

        // Refund limits: the unsettled return value and a reference for UPI.
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/returns/{returnId}/refunds", new { amount = 106m, paymentMethodId = cash }), "resolution_exceeds_return");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/v1/returns/{returnId}/refunds", new { amount = 60m, paymentMethodId = upi })).StatusCode);
        var refunded = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/returns/{returnId}/refunds", new
        {
            amount = 60m, paymentMethodId = upi, referenceNumber = "UPI-REF-77", remarks = "Paid back at counter",
        }), HttpStatusCode.OK);
        var refund = Assert.Single(refunded["refunds"]!.AsArray())!;
        Assert.Equal("RFD-000001", refund["refundNumber"]!.GetValue<string>());
        Assert.Equal("upi", refund["methodCode"]!.GetValue<string>());
        Assert.Equal(60m, refunded["resolvedAmount"]!.GetValue<decimal>());
        Assert.Equal(45m, refunded["unresolvedAmount"]!.GetValue<decimal>());

        // The first settlement issued the GST credit note from the invoice line's snapshot.
        var suffix = (FinancialYearStart(s.Today) % 100).ToString("00", CultureInfo.InvariantCulture);
        Assert.Equal($"CN-1-{suffix}", refunded["creditNote"]!["creditNoteNumber"]!.GetValue<string>());
        var note = await GetAsync(client, $"/api/v1/returns/{returnId}/credit-note");
        Assert.Equal("reverse_gst", note["gstTreatment"]!.GetValue<string>());
        Assert.Equal(100m, note["taxableAmount"]!.GetValue<decimal>());
        Assert.Equal(2.5m, note["cgstAmount"]!.GetValue<decimal>());
        Assert.Equal(2.5m, note["sgstAmount"]!.GetValue<decimal>());
        Assert.Equal(105m, note["totalAmount"]!.GetValue<decimal>());
        Assert.Equal(invoiceBefore["invoiceNumber"]!.GetValue<string>(), note["invoiceNumber"]!.GetValue<string>());
        var noteLine = Assert.Single(note["items"]!.AsArray())!;
        Assert.Equal(5m, noteLine["gstRate"]!.GetValue<decimal>());
        Assert.Equal("100630", noteLine["hsnSacCode"]!.GetValue<string>());
        Assert.True(JsonNode.DeepEquals(invoiceBefore["items"]![0]!["taxSnapshot"], noteLine["taxSnapshot"]), "The credit note keeps the invoice line's GST snapshot.");
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/returns/{returnId}/credit-note", new { }), "credit_note_exists");

        // Credit note PDF: rendered once, stored privately and reused.
        var creditNoteId = Id(note, "creditNoteId");
        using (var pdf = await client.GetAsync($"/api/v1/credit-notes/{creditNoteId}/pdf"))
        {
            Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
            Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
            Assert.StartsWith($"CreditNote-CN-1-{suffix}", pdf.Content.Headers.ContentDisposition!.FileNameStar ?? pdf.Content.Headers.ContentDisposition.FileName!.Trim('"'), StringComparison.Ordinal);
            var bytes = await pdf.Content.ReadAsByteArrayAsync();
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        }
        var key = await Scalar<string>($"SELECT pdf_storage_key FROM credit_notes WHERE credit_note_id = '{creditNoteId}'");
        Assert.StartsWith("private/", key, StringComparison.Ordinal);
        using (var again = await client.GetAsync($"/api/v1/credit-notes/{creditNoteId}/pdf?inline=true")) Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(key, await Scalar<string>($"SELECT pdf_storage_key FROM credit_notes WHERE credit_note_id = '{creditNoteId}'"));

        // Completion needs full settlement and inspected stock.
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/returns/{returnId}/complete", new { }), "return_not_resolved");
        var credited = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/returns/{returnId}/customer-credit", new { amount = 45m }), HttpStatusCode.OK);
        Assert.Equal(0m, credited["unresolvedAmount"]!.GetValue<decimal>());
        Assert.Equal(["refund", "customer_credit"], credited["resolutions"]!.AsArray().Select(x => x!["resolutionType"]!.GetValue<string>()));
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/returns/{returnId}/refunds", new { amount = 1m, paymentMethodId = cash }), "resolution_exceeds_return");
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/returns/{returnId}/complete", new { }), "disposition_incomplete");
        var itemId = Id(credited["items"]![0]!, "salesReturnItemId");
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/returns/{returnId}/stock-dispositions", new
        {
            items = new[] { new { salesReturnItemId = itemId, condition = "good", quantity = 2m } },
        }), "disposition_exceeds_return");
        var disposed = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/returns/{returnId}/stock-dispositions", new
        {
            items = new[]
            {
                new { salesReturnItemId = itemId, condition = "good", quantity = 0.5m, location = "Shelf A" },
                new { salesReturnItemId = itemId, condition = "damaged", quantity = 0.5m, location = "Damaged bin" },
            },
        }), HttpStatusCode.OK);
        var buckets = disposed["dispositions"]!.AsArray().ToDictionary(x => x!["condition"]!.GetValue<string>(), x => x!);
        Assert.Equal("sellable", buckets["good"]["stockBucket"]!.GetValue<string>());
        Assert.True(buckets["good"]["restockable"]!.GetValue<bool>());
        Assert.Equal("damaged", buckets["damaged"]["stockBucket"]!.GetValue<string>());
        Assert.False(buckets["damaged"]["restockable"]!.GetValue<bool>());
        Assert.True(disposed["dispositionComplete"]!.GetValue<bool>());

        var completed = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/returns/{returnId}/complete", new { remark = "Done" }), HttpStatusCode.OK);
        Assert.Equal("completed", completed["status"]!.GetValue<string>());
        Assert.Equal("not_tracked", completed["inventoryStatus"]!.GetValue<string>()); // inventory is disabled for this shop
        Assert.Empty(completed["allowedActions"]!.AsArray());
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/returns/{returnId}/cancel", new { reason = "x" }), "invalid_return_status");

        // The invoice is never changed by the return.
        var invoiceAfter = await GetAsync(client, $"/api/v1/invoices/{invoiceId}");
        foreach (var field in new[] { "grandTotal", "taxableAmount", "cgstAmount", "sgstAmount", "taxAmount" })
            Assert.Equal(invoiceBefore[field]!.GetValue<decimal>(), invoiceAfter[field]!.GetValue<decimal>());
        Assert.Equal(210m, invoiceAfter["amountPaid"]!.GetValue<decimal>()); // the cash payment; the refund is a separate record
        Assert.Equal("paid", invoiceAfter["paymentStatus"]!.GetValue<string>());
        Assert.Equal(2m, invoiceAfter["items"]![0]!["quantity"]!.GetValue<decimal>());
        Assert.Single((await GetArrayAsync(client, $"/api/v1/invoices/{invoiceId}/credit-notes")));

        // Refunds cannot exceed what was paid on the invoice: a second unpaid invoice gets no refund.
        var (unpaidInvoice, unpaidLine, _) = await InvoiceAsync(client, s, 1);
        var unpaidReturn = Id(await CreateReturnAsync(client, unpaidInvoice, unpaidLine, 1m, submit: true), "salesReturnId");
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/returns/{unpaidReturn}/approve", new { gstTreatment = "value_only" }), HttpStatusCode.OK);
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/returns/{unpaidReturn}/refunds", new { amount = 10m, paymentMethodId = cash }), "refund_exceeds_paid");

        // A value-only credit note credits the full value without reducing GST.
        var valueNote = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/returns/{unpaidReturn}/credit-note", new { }), HttpStatusCode.Created);
        Assert.Equal($"CN-2-{suffix}", valueNote["creditNoteNumber"]!.GetValue<string>());
        Assert.Equal("value_only", valueNote["gstTreatment"]!.GetValue<string>());
        Assert.Equal(0m, valueNote["taxAmount"]!.GetValue<decimal>());
        Assert.Equal(105m, valueNote["taxableAmount"]!.GetValue<decimal>());
        Assert.Equal(105m, valueNote["totalAmount"]!.GetValue<decimal>());

        // Invoices with returns cannot be cancelled.
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/invoices/{unpaidInvoice}/cancel", new { reason = "Mistake" }), "invoice_has_returns");
    }

    [Fact]
    public async Task CustomerCreditIsALedgerUsableOnInvoicesAndReplacementsChargeTheDifference()
    {
        var s = await SetupAsync("ret-credit");
        using var client = fixture.Client(s.Owner.Token);
        var (invoiceA, lineA, _) = await InvoiceAsync(client, s, 1);
        var returnA = Id(await CreateReturnAsync(client, invoiceA, lineA, 1m, submit: true), "salesReturnId");
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/returns/{returnA}/approve", new { }), HttpStatusCode.OK);
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/returns/{returnA}/customer-credit", new { amount = 105.01m }), "resolution_exceeds_return");
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/returns/{returnA}/customer-credit", new { amount = 105m }), HttpStatusCode.OK);

        var ledger = await GetAsync(client, $"/api/v1/customers/{s.CustomerId}/store-credit");
        Assert.Equal(105m, ledger["balance"]!.GetValue<decimal>());
        var issued = Assert.Single(ledger["entries"]!.AsArray())!;
        Assert.Equal("credit_issued", issued["transactionType"]!.GetValue<string>());
        Assert.Equal(returnA, Id(issued, "salesReturnId"));
        var balance = await GetAsync(client, $"/api/v1/customers/{s.CustomerId}/outstanding");
        Assert.Equal(105m, balance["creditBalance"]!.GetValue<decimal>());
        Assert.Equal(0m, balance["netBalance"]!.GetValue<decimal>()); // 105 outstanding on invoice A, 105 credit

        // Credit pays a later invoice through a payment with the reserved method; over-use is refused.
        var (invoiceB, lineB, _) = await InvoiceAsync(client, s, 2);
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/customers/{s.CustomerId}/store-credit/apply", new { invoiceId = invoiceB, amount = 150m }), "insufficient_customer_credit");
        var applied = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/customers/{s.CustomerId}/store-credit/apply", new { invoiceId = invoiceB, amount = 105m }), HttpStatusCode.OK);
        Assert.Equal(0m, applied["balanceAfter"]!.GetValue<decimal>());
        Assert.Equal(105m, applied["invoiceOutstanding"]!.GetValue<decimal>());
        var creditPayment = await GetAsync(client, $"/api/v1/payments/{Id(applied, "paymentId")}");
        Assert.Equal("customer_credit", creditPayment["methodCode"]!.GetValue<string>());
        Assert.Equal("partially_paid", (await GetAsync(client, $"/api/v1/invoices/{invoiceB}"))["paymentStatus"]!.GetValue<string>());

        // The reserved method cannot be used for money received, and credit allocations are not reversed one by one.
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/invoices/{invoiceB}/payments",
            new { paymentMethodId = Id(creditPayment, "paymentMethodId"), amount = 1m }), "payment_method_reserved");
        await ExpectConflict(client.PostAsJsonAsync("/api/v1/payment-methods", new { methodCode = "customer_credit", methodName = "Mine" }), "payment_method_reserved");
        await ExpectConflict(client.PostAsJsonAsync(
            $"/api/v1/payments/{Id(applied, "paymentId")}/allocations/{Id(creditPayment["allocations"]![0]!, "paymentAllocationId")}/reverse",
            new { reason = "Wrong invoice" }), "customer_credit_allocation_reversal");

        // Reversing the credit payment restores the credit.
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/payments/{Id(applied, "paymentId")}/reverse", new { reason = "Applied to the wrong invoice" }), HttpStatusCode.OK);
        ledger = await GetAsync(client, $"/api/v1/customers/{s.CustomerId}/store-credit");
        Assert.Equal(105m, ledger["balance"]!.GetValue<decimal>());
        Assert.Equal(["credit_restored", "credit_applied", "credit_issued"], ledger["entries"]!.AsArray().Select(x => x!["transactionType"]!.GetValue<string>()));
        Assert.Equal("unpaid", (await GetAsync(client, $"/api/v1/invoices/{invoiceB}"))["paymentStatus"]!.GetValue<string>());

        // Replacement: 2 units returned (210.00) replaced by 3 units (315.00); the customer pays the 105.00 difference.
        var returnB = Id(await CreateReturnAsync(client, invoiceB, lineB, 2m, submit: true), "salesReturnId");
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/returns/{returnB}/approve", new { }), HttpStatusCode.OK);
        var replaced = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/returns/{returnB}/replacements", new
        {
            items = new[] { new { productSkuId = s.SkuId, quantity = 3m } }, remarks = "Exchange for fresh stock",
        }), HttpStatusCode.OK);
        var replacement = Assert.Single(replaced["replacements"]!.AsArray())!;
        Assert.Equal(315m, replacement["replacementValue"]!.GetValue<decimal>());
        Assert.Equal(210m, replacement["appliedReturnAmount"]!.GetValue<decimal>());
        Assert.Equal(105m, replacement["priceDifference"]!.GetValue<decimal>());
        Assert.Equal(0m, replaced["unresolvedAmount"]!.GetValue<decimal>());
        Assert.Equal("replacement", replaced["resolutions"]![0]!["resolutionType"]!.GetValue<string>());
        var order = await GetAsync(client, $"/api/v1/orders/{Id(replacement, "orderId")}");
        Assert.Equal("draft", order["status"]!.GetValue<string>());
        Assert.Equal(s.CustomerId, Id(order, "customerId"));
        Assert.Equal(315m, order["grandTotal"]!.GetValue<decimal>());
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/returns/{returnB}/replacements", new
        {
            items = new[] { new { productSkuId = s.SkuId, quantity = 1m } },
        }), "return_fully_resolved");

        // The replacement value is credit reserved for the replacement invoice; the ledger balance is consistent.
        ledger = await GetAsync(client, $"/api/v1/customers/{s.CustomerId}/store-credit");
        Assert.Equal(315m, ledger["balance"]!.GetValue<decimal>());
        Assert.Equal(Id(replacement, "replacementOrderId"), Id(ledger["entries"]![0]!, "replacementOrderId"));
        Assert.Equal(315m, ledger["totalIssued"]!.GetValue<decimal>() - ledger["totalApplied"]!.GetValue<decimal>());
        var entries = ledger["entries"]!.AsArray().Reverse().ToList();
        var running = 0m;
        for (var i = 0; i < entries.Count; i++)
        {
            running += entries[i]!["amount"]!.GetValue<decimal>();
            Assert.Equal(i + 1, entries[i]!["entryNumber"]!.GetValue<long>());
            Assert.Equal(running, entries[i]!["balanceAfter"]!.GetValue<decimal>());
        }

        // The database refuses ledger entries that break the running balance, and ledger rows are never rewritten.
        var broken = await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync($"""
            INSERT INTO customer_credit_transactions (customer_credit_transaction_id, tenant_id, shop_id, customer_id, entry_number,
                transaction_type, amount, balance_after, created_by_user_id, created_at)
            VALUES (gen_random_uuid(), '{s.Owner.TenantId}', '{s.Owner.ShopId}', '{s.CustomerId}', 5, 'credit_issued', 10, 9999, '{s.Owner.Owner.UserId}', now())
            """));
        Assert.StartsWith("customer_credit_ledger", broken.MessageText, StringComparison.Ordinal);
        Assert.Equal(PostgresErrorCodes.RestrictViolation, (await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(
            $"UPDATE customer_credit_transactions SET amount = 1 WHERE customer_id = '{s.CustomerId}'"))).SqlState);
    }

    [Fact]
    public async Task ReturnsAreIsolatedByTenantAndShopAndKeepAttachmentsPrivate()
    {
        var s = await SetupAsync("ret-iso");
        using var client = fixture.Client(s.Owner.Token);
        var (invoiceId, lineId, _) = await InvoiceAsync(client, s, 1);
        var created = await CreateReturnAsync(client, invoiceId, lineId, 1m);
        var returnId = Id(created, "salesReturnId");

        // Attachments: images or PDFs checked by content, served only through the API.
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, 1, 2, 3 };
        var withPhoto = await ReadAsync(await client.PostAsync($"/api/v1/returns/{returnId}/attachments", ApiTestFiles.File(png, "torn-pack.png", "image/png")), HttpStatusCode.OK);
        var attachment = Assert.Single(withPhoto["attachments"]!.AsArray())!;
        Assert.Equal("image/png", attachment["contentType"]!.GetValue<string>());
        var pdfBytes = System.Text.Encoding.ASCII.GetBytes("%PDF-1.4\n%test\n");
        await ReadAsync(await client.PostAsync($"/api/v1/returns/{returnId}/attachments", ApiTestFiles.File(pdfBytes, "bill.pdf", "application/pdf")), HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync($"/api/v1/returns/{returnId}/attachments",
            ApiTestFiles.File(System.Text.Encoding.ASCII.GetBytes("hello"), "note.txt", "text/plain"))).StatusCode);
        using (var download = await client.GetAsync($"/api/v1/returns/{returnId}/attachments/{Id(attachment, "salesReturnAttachmentId")}"))
        {
            Assert.Equal(HttpStatusCode.OK, download.StatusCode);
            Assert.Equal(png, await download.Content.ReadAsByteArrayAsync());
        }
        Assert.StartsWith("private/", await Scalar<string>($"SELECT storage_key FROM sales_return_attachments WHERE sales_return_id = '{returnId}' LIMIT 1"), StringComparison.Ordinal);

        // Another business and another shop see nothing.
        var other = await fixture.OnboardAsync("ret-iso-other");
        using var otherClient = fixture.Client(other.Token);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync($"/api/v1/returns/{returnId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync($"/api/v1/invoices/{invoiceId}/returnable")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.PostAsJsonAsync("/api/v1/returns", ReturnRequest(invoiceId, lineId, 1m))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.PostAsJsonAsync($"/api/v1/returns/{returnId}/submit", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync($"/api/v1/customers/{s.CustomerId}/store-credit")).StatusCode);
        Assert.Equal(0, (await GetAsync(otherClient, "/api/v1/returns"))["totalCount"]!.GetValue<int>());
        var secondShop = await ReadAsync(await client.PostAsJsonAsync("/api/v1/shops", ShopTestData.Create(shopName: "Returns Branch", mobile: "9876543288")), HttpStatusCode.Created);
        using var shopClient = fixture.Client(fixture.Token(s.Owner.Owner, s.Owner.TenantId, Id(secondShop, "shopId")));
        Assert.Equal(HttpStatusCode.NotFound, (await shopClient.GetAsync($"/api/v1/returns/{returnId}")).StatusCode);
        Assert.Equal(0, (await GetAsync(shopClient, "/api/v1/returns"))["totalCount"]!.GetValue<int>());

        // Inventory managers have no access to returns.
        var stock = await fixture.CreateUserAsync("ret-iso-stock");
        await fixture.AddMemberAsync(s.Owner.TenantId, stock.UserId, "inventory_manager");
        using var stockClient = fixture.Client(fixture.Token(stock, s.Owner.TenantId, s.Owner.ShopId));
        Assert.Equal(HttpStatusCode.Forbidden, (await stockClient.GetAsync("/api/v1/returns")).StatusCode);

        // Settle the return so every table has rows, then check row-level security and immutability.
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/returns/{returnId}/submit", new { }), HttpStatusCode.OK);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/returns/{returnId}/approve", new { }), HttpStatusCode.OK);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/returns/{returnId}/customer-credit", new { amount = 105m }), HttpStatusCode.OK);
        await using (var app = new NpgsqlConnection(ApiTestFixture.AppConnectionString))
        {
            await app.OpenAsync();
            await using var tx = await app.BeginTransactionAsync();
            await new NpgsqlCommand($"SELECT set_config('app.current_tenant_id','{other.TenantId}',true)", app, tx).ExecuteNonQueryAsync();
            foreach (var table in new[] { "sales_returns", "sales_return_items", "sales_return_approvals", "sales_return_attachments",
                         "sales_return_resolutions", "credit_notes", "credit_note_items", "customer_credit_transactions" })
                Assert.Equal(0L, await new NpgsqlCommand($"SELECT count(*) FROM {table} WHERE tenant_id = '{s.Owner.TenantId}'", app, tx).ExecuteScalarAsync());
        }
        async Task<string> Fails(string sql) => (await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(sql))).SqlState;
        Assert.Equal(PostgresErrorCodes.RestrictViolation, await Fails($"DELETE FROM sales_returns WHERE sales_return_id = '{returnId}'"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, await Fails($"DELETE FROM sales_return_approvals WHERE sales_return_id = '{returnId}'"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, await Fails($"UPDATE credit_notes SET reason = 'x' WHERE sales_return_id = '{returnId}'"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, await Fails($"DELETE FROM credit_notes WHERE sales_return_id = '{returnId}'"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, await Fails($"UPDATE sales_return_resolutions SET amount = 1 WHERE sales_return_id = '{returnId}'"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, await Fails("TRUNCATE sales_return_approvals"));
        Assert.Equal(PostgresErrorCodes.RaiseException, await Fails($"DELETE FROM sales_return_items WHERE sales_return_id = '{returnId}'"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, await Fails($"UPDATE sales_returns SET resolved_amount = total_amount + 1 WHERE sales_return_id = '{returnId}'"));
    }

    [Fact]
    public async Task ConcurrentReturnsForTheLastUnitsCreateOnlyOne()
    {
        var s = await SetupAsync("ret-race");
        using var client = fixture.Client(s.Owner.Token);
        var (invoiceId, lineId, _) = await InvoiceAsync(client, s, 1);
        using var a = fixture.Client(s.Owner.Token);
        using var b = fixture.Client(s.Owner.Token);
        var responses = await Task.WhenAll(
            a.PostAsJsonAsync("/api/v1/returns", ReturnRequest(invoiceId, lineId, 1m)),
            b.PostAsJsonAsync("/api/v1/returns", ReturnRequest(invoiceId, lineId, 1m)));
        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], responses.Select(x => x.StatusCode).Order());
        foreach (var response in responses) response.Dispose();
        Assert.Equal(1, (await GetAsync(client, $"/api/v1/returns?invoiceId={invoiceId}"))["totalCount"]!.GetValue<int>());
    }

    // ---- helpers ----

    private sealed record Setup(OnboardedOwner Owner, DateOnly Today, Guid CustomerId, Guid SkuId);

    private static object ReturnRequest(Guid invoiceId, Guid lineId, decimal quantity, bool submit = false) => new
    {
        invoiceId, reasonCode = "damaged", remarks = "Pack torn", submit,
        items = new[] { new { invoiceItemId = lineId, quantity, condition = "damaged" } },
    };

    private static async Task<JsonNode> CreateReturnAsync(HttpClient client, Guid invoiceId, Guid lineId, decimal quantity, bool submit = false) =>
        await ReadAsync(await client.PostAsJsonAsync("/api/v1/returns", ReturnRequest(invoiceId, lineId, quantity, submit)), HttpStatusCode.Created);

    /// <summary>A confirmed order for <paramref name="quantity"/> units, invoiced in full. Returns invoice, line and order ids.</summary>
    private static async Task<(Guid InvoiceId, Guid LineId, Guid OrderId)> InvoiceAsync(HttpClient client, Setup s, decimal quantity)
    {
        var order = await ReadAsync(await client.PostAsJsonAsync("/api/v1/orders", new
        {
            customerId = s.CustomerId, fulfillmentType = "collection", placeOfSupplyState = "Maharashtra",
            items = new[] { new { productSkuId = s.SkuId, quantity } },
        }), HttpStatusCode.Created);
        var orderId = Id(order, "orderId");
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{orderId}/submit", new { }), HttpStatusCode.OK);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{orderId}/confirm", new { remark = "OK" }), HttpStatusCode.OK);
        var invoice = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{orderId}/invoices", new { }), HttpStatusCode.Created);
        return (Id(invoice, "invoiceId"), Id(invoice["items"]![0]!, "invoiceItemId"), orderId);
    }

    private async Task<Setup> SetupAsync(string label)
    {
        var owner = await fixture.OnboardAsync(label);
        using var client = fixture.Client(owner.Token);
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/shops/{owner.ShopId}/settings", new
        {
            general = new { displayName = "Sharma Kirana", defaultLanguage = "en", timeZone = "Asia/Kolkata", dateFormat = "dd-MM-yyyy", currencyCode = "INR" },
            billing = new { invoiceFooterText = "Thank you", showLogoOnInvoice = false, defaultPaymentTermsDays = 7 },
            tax = new { gstEnabled = true, gstCalculationMode = "exclusive", businessGstin = "27AAPFU0939F1ZV" },
            orders = new { orderNumberPrefix = "ORD-", priceLockMode = "at_confirmation", requireOwnerConfirmation = true, allowPartialFulfillment = false },
            inventory = new { inventoryEnabled = false, allowNegativeStock = false },
        }), HttpStatusCode.OK);
        var customerId = Id(await ReadAsync(await client.PostAsJsonAsync("/api/v1/customers", new
        {
            customerName = "Asha Traders", mobileNumber = "+919811100001", customerTypeId = RetailType, billingAddressLine1 = "5 Station Road",
            city = "Pune", state = "Maharashtra", country = "India", pinCode = "411002",
        }), HttpStatusCode.Created), "customerId");
        var category = await ReadAsync(await client.PostAsJsonAsync("/api/v1/product-categories", new { categoryName = "Return Grains" }), HttpStatusCode.Created);
        var product = await ReadAsync(await client.PostAsJsonAsync("/api/v1/products", new
        {
            productName = "Return Rice", productCategoryId = Id(category, "productCategoryId"), baseUnitId = Kg,
        }), HttpStatusCode.Created);
        var productId = Id(product, "productId");
        var packaging = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/products/{productId}/packaging", new
        {
            packagingType = "fixed", sellingUnitId = Packet, packQuantity = 1m, packUnitId = Kg,
        }), HttpStatusCode.Created);
        var skuId = Id(await ReadAsync(await client.PostAsJsonAsync($"/api/v1/products/{productId}/skus", new
        {
            productPackagingOptionId = Id(packaging, "productPackagingOptionId"), skuCode = "RET-RICE-1KG",
        }), HttpStatusCode.Created), "productSkuId");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata")).DateTime);
        var rate = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/shops/{owner.ShopId}/gst/rates", new
        {
            rateCode = "RET5", rateName = "Five", ratePercentage = 5m, effectiveFrom = today.AddDays(-30), effectiveTo = (DateOnly?)null,
        }), HttpStatusCode.Created);
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/shops/{owner.ShopId}/gst/products/{productId}/configurations", new
        {
            productSkuId = skuId, gstTaxRateId = Id(rate, "gstTaxRateId"), isTaxExempt = false, hsnSacCode = "100630",
        }), HttpStatusCode.OK);
        var priceList = await ReadAsync(await client.PostAsJsonAsync("/api/v1/price-lists", new
        {
            priceListName = "Return retail", priceListType = "retail", isDefault = true,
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

    private static async Task<T> Scalar<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(ApiTestFixture.Connection);
        await connection.OpenAsync();
        return (T)(await new NpgsqlCommand(sql, connection).ExecuteScalarAsync())!;
    }

    private static int FinancialYearStart(DateOnly date) => date.Month >= 4 ? date.Year : date.Year - 1;

    private static Guid Id(JsonNode node, string property) => node[property]!.GetValue<Guid>();
}
