#pragma warning disable CA1861 // inline request payloads in tests
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Vyapar.Application.Inventory;
using Vyapar.Domain.Entities.Inventory;
using Vyapar.Infrastructure.Outbox;
using Vyapar.Infrastructure.Persistence;
using Vyapar.Infrastructure.Persistence.Repositories.Inventory;
using static Vyapar.Infrastructure.IntegrationTests.ApiJson;

namespace Vyapar.Infrastructure.IntegrationTests;

/// <summary>
/// Optional inventory: warehouses, stock-in, order reservation and fulfillment, returns, transfers, adjustments,
/// low-stock events, valuation, concurrency and isolation. Prices: Stock Rice 1 kg at 100.00 + 5% GST.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class InventoryApiTests(ApiTestFixture fixture)
{
    private static readonly Guid Kg = Guid.Parse("00000000-0000-0000-0000-000000003001");
    private static readonly Guid Packet = Guid.Parse("00000000-0000-0000-0000-000000003008");
    private static readonly Guid RetailType = Guid.Parse("00000000-0000-0000-0000-000000002001");

    [Fact]
    public async Task InventoryIsOptionalAndOrdersWorkUnchangedWhenItIsOff()
    {
        var s = await SetupAsync("inv-off", enable: false);
        using var client = fixture.Client(s.Owner.Token);

        // Inventory off: orders go all the way through with no stock and nothing is recorded.
        var orderId = await OrderAsync(client, s, 5m);
        await CompleteOrderAsync(client, orderId);
        Assert.Equal(0L, await Scalar<long>($"SELECT count(*) FROM inventory_transactions WHERE order_id = '{orderId}'"));
        await ExpectConflict(client.PostAsJsonAsync("/api/v1/inventory/stock-in", StockIn(s.WarehouseOrEmpty, s.SkuId, 1m, 10m)), "inventory_disabled");

        var settings = await GetAsync(client, "/api/v1/inventory/settings");
        Assert.False(settings["inventoryEnabled"]!.GetValue<bool>());
        Assert.Null(settings["defaultWarehouseId"]);

        // Switching it on gives the shop a MAIN default warehouse; negative stock needs inventory on.
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/v1/inventory/settings", InventorySettings(false, allowNegative: true))).StatusCode);
        var enabled = await ReadAsync(await client.PutAsJsonAsync("/api/v1/inventory/settings", InventorySettings(true)), HttpStatusCode.OK);
        Assert.True(enabled["inventoryEnabled"]!.GetValue<bool>());
        Assert.Equal("Main warehouse", enabled["defaultWarehouseName"]!.GetValue<string>());
        var warehouses = await GetArrayAsync(client, "/api/v1/warehouses");
        Assert.Equal("MAIN", Assert.Single(warehouses)!["warehouseCode"]!.GetValue<string>());
        Assert.True(warehouses[0]!["isDefault"]!.GetValue<bool>());

        // The completed order from before is not back-filled; new stock-in works now.
        var main = Id(warehouses[0]!, "warehouseId");
        await ReadAsync(await client.PostAsJsonAsync("/api/v1/inventory/stock-in", StockIn(main, s.SkuId, 3m, 10m)), HttpStatusCode.Created);
        Assert.Equal(3m, (await SkuStockAsync(client, s.SkuId))["onHandQuantity"]!.GetValue<decimal>());

        // Turning it off again leaves stock untouched and orders untracked.
        await ReadAsync(await client.PutAsJsonAsync("/api/v1/inventory/settings", InventorySettings(false)), HttpStatusCode.OK);
        var later = await OrderAsync(client, s, 10m);
        await CompleteOrderAsync(client, later);
        Assert.Equal(3m, (await SkuStockAsync(client, s.SkuId))["onHandQuantity"]!.GetValue<decimal>());
    }

    [Fact]
    public async Task OrdersReserveOnConfirmationDeductOnFulfillmentAndReleaseOnCancellation()
    {
        var s = await SetupAsync("inv-orders");
        using var client = fixture.Client(s.Owner.Token);
        var stockIn = await ReadAsync(await client.PostAsJsonAsync("/api/v1/inventory/stock-in", new
        {
            warehouseId = s.WarehouseId, transactionType = "opening_stock", referenceNumber = "OPEN-1",
            items = new[] { new { productSkuId = s.SkuId, quantity = 10m, unitCost = 40m } },
        }), HttpStatusCode.Created);
        var opening = Assert.Single(stockIn["transactions"]!.AsArray())!;
        Assert.Equal("opening_stock", opening["transactionType"]!.GetValue<string>());
        Assert.Equal(0m, opening["previousQuantity"]!.GetValue<decimal>());
        Assert.Equal(10m, opening["updatedQuantity"]!.GetValue<decimal>());

        // A draft holds nothing; confirmation reserves.
        var orderId = await DraftAsync(client, s, 4m);
        Assert.Equal(0m, (await SkuStockAsync(client, s.SkuId))["reservedQuantity"]!.GetValue<decimal>());
        await ConfirmAsync(client, orderId);
        var stock = await SkuStockAsync(client, s.SkuId);
        Assert.Equal(10m, stock["onHandQuantity"]!.GetValue<decimal>());
        Assert.Equal(4m, stock["reservedQuantity"]!.GetValue<decimal>());
        Assert.Equal(6m, stock["availableQuantity"]!.GetValue<decimal>());

        // Overselling is refused at confirmation: 7 more than the 6 available.
        var big = await DraftAsync(client, s, 7m);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{big}/submit", new { }), HttpStatusCode.OK);
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/orders/{big}/confirm", new { remark = "OK" }), "insufficient_stock");
        Assert.Equal("pending_confirmation", (await GetAsync(client, $"/api/v1/orders/{big}"))["status"]!.GetValue<string>());

        // Completing (collecting) the order deducts it and consumes the reservation.
        await CompleteOrderAsync(client, orderId, confirm: false);
        stock = await SkuStockAsync(client, s.SkuId);
        Assert.Equal(6m, stock["onHandQuantity"]!.GetValue<decimal>());
        Assert.Equal(0m, stock["reservedQuantity"]!.GetValue<decimal>());
        var history = await GetAsync(client, $"/api/v1/inventory/transactions?orderId={orderId}");
        Assert.Equal(["reservation", "reservation_release", "sales_out"],
            history["items"]!.AsArray().Select(x => x!["transactionType"]!.GetValue<string>()).Order());

        // Cancelling a confirmed order releases its reservation.
        var cancelled = await DraftAsync(client, s, 3m);
        await ConfirmAsync(client, cancelled);
        Assert.Equal(3m, (await SkuStockAsync(client, s.SkuId))["availableQuantity"]!.GetValue<decimal>());
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{cancelled}/cancel", new { reason = "Customer cancelled" }), HttpStatusCode.OK);
        stock = await SkuStockAsync(client, s.SkuId);
        Assert.Equal(0m, stock["reservedQuantity"]!.GetValue<decimal>());
        Assert.Equal(6m, stock["availableQuantity"]!.GetValue<decimal>());

        // With negative stock allowed the big order goes through and stock goes below zero on fulfillment.
        await ReadAsync(await client.PutAsJsonAsync("/api/v1/inventory/settings", InventorySettings(true, allowNegative: true, defaultWarehouse: s.WarehouseId)), HttpStatusCode.OK);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{big}/confirm", new { remark = "OK" }), HttpStatusCode.OK);
        Assert.Equal(-1m, (await SkuStockAsync(client, s.SkuId))["availableQuantity"]!.GetValue<decimal>());
        await CompleteOrderAsync(client, big, confirm: false);
        Assert.Equal(-1m, (await SkuStockAsync(client, s.SkuId))["onHandQuantity"]!.GetValue<decimal>());

        // Without reservation, confirmation holds nothing and fulfillment still checks stock.
        await ReadAsync(await client.PutAsJsonAsync("/api/v1/inventory/settings", InventorySettings(true, reserve: false, defaultWarehouse: s.WarehouseId)), HttpStatusCode.OK);
        await ReadAsync(await client.PostAsJsonAsync("/api/v1/inventory/stock-in", StockIn(s.WarehouseId, s.SkuId, 3m, 40m)), HttpStatusCode.Created);
        var unreserved = await DraftAsync(client, s, 5m);
        await ConfirmAsync(client, unreserved);
        Assert.Equal(0m, (await SkuStockAsync(client, s.SkuId))["reservedQuantity"]!.GetValue<decimal>());
        await ReadAsync(await client.PutAsync($"/api/v1/orders/{unreserved}/status/processing", JsonContent.Create(new { })), HttpStatusCode.OK);
        await ReadAsync(await client.PutAsync($"/api/v1/orders/{unreserved}/status/ready_for_collection", JsonContent.Create(new { })), HttpStatusCode.OK);
        await ExpectConflict(client.PutAsync($"/api/v1/orders/{unreserved}/status/completed", JsonContent.Create(new { })), "insufficient_stock");
    }

    [Fact]
    public async Task BulkFulfillmentDeductsOnlyFulfilledQuantitiesAndRestoresCancelledFulfillments()
    {
        var s = await SetupAsync("inv-bulk", partialFulfillment: true);
        using var client = fixture.Client(s.Owner.Token);
        await ReadAsync(await client.PostAsJsonAsync("/api/v1/inventory/stock-in", StockIn(s.WarehouseId, s.SkuId, 12m, 50m)), HttpStatusCode.Created);

        var draft = await ReadAsync(await client.PostAsJsonAsync("/api/v1/bulk-orders", new
        {
            customerId = s.CustomerId, fulfillmentType = "collection", placeOfSupplyState = "Maharashtra",
            items = new[] { new { productSkuId = s.SkuId, quantity = 10m } },
        }), HttpStatusCode.Created);
        var orderId = Id(draft["order"]!, "orderId");
        var itemId = Id(draft["order"]!["items"]![0]!, "orderItemId");
        await ConfirmAsync(client, orderId);
        Assert.Equal(10m, (await SkuStockAsync(client, s.SkuId))["reservedQuantity"]!.GetValue<decimal>());

        // Partial fulfillment: 4 fulfilled out of a planned 6 deducts exactly 4.
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var fulfillment = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/bulk-orders/{orderId}/fulfillments", new
        {
            scheduledDate = today, fulfillmentType = "collection", items = new[] { new { orderItemId = itemId, plannedQuantity = 6m } },
        }), HttpStatusCode.OK);
        var fulfillmentId = Id(fulfillment, "orderFulfillmentId");
        Assert.Equal(10m, (await SkuStockAsync(client, s.SkuId))["reservedQuantity"]!.GetValue<decimal>());
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/bulk-orders/{orderId}/fulfillments/{fulfillmentId}/record", new
        {
            fulfilledDate = today, items = new[] { new { orderItemId = itemId, fulfilledQuantity = 4m } },
        }), HttpStatusCode.OK);
        var stock = await SkuStockAsync(client, s.SkuId);
        Assert.Equal(8m, stock["onHandQuantity"]!.GetValue<decimal>());
        Assert.Equal(6m, stock["reservedQuantity"]!.GetValue<decimal>());
        Assert.Equal(2m, stock["availableQuantity"]!.GetValue<decimal>());
        var outRow = (await GetAsync(client, $"/api/v1/inventory/transactions?orderId={orderId}&transactionType=sales_out"))["items"]!.AsArray().Single()!;
        Assert.Equal(-4m, outRow["quantity"]!.GetValue<decimal>());
        Assert.Equal(12m, outRow["previousQuantity"]!.GetValue<decimal>());
        Assert.Equal(8m, outRow["updatedQuantity"]!.GetValue<decimal>());

        // Cancelling the recorded fulfillment puts the 4 back and reserves them again.
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/bulk-orders/{orderId}/fulfillments/{fulfillmentId}/cancel", new { reason = "Recorded by mistake" }), HttpStatusCode.OK);
        stock = await SkuStockAsync(client, s.SkuId);
        Assert.Equal(12m, stock["onHandQuantity"]!.GetValue<decimal>());
        Assert.Equal(10m, stock["reservedQuantity"]!.GetValue<decimal>());
        Assert.Equal(1, (await GetAsync(client, $"/api/v1/inventory/transactions?orderId={orderId}&transactionType=correction"))["totalCount"]!.GetValue<int>());

        // Fulfil 3, then close the remainder: the other 7 are released.
        var second = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/bulk-orders/{orderId}/fulfillments", new
        {
            scheduledDate = today, fulfillmentType = "collection", items = new[] { new { orderItemId = itemId, plannedQuantity = 3m } },
        }), HttpStatusCode.OK);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/bulk-orders/{orderId}/fulfillments/{Id(second, "orderFulfillmentId")}/record", new
        {
            fulfilledDate = today, items = new[] { new { orderItemId = itemId, fulfilledQuantity = 3m } },
        }), HttpStatusCode.OK);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/bulk-orders/{orderId}/close-remaining", new { reason = "Customer needs no more" }), HttpStatusCode.OK);
        stock = await SkuStockAsync(client, s.SkuId);
        Assert.Equal(9m, stock["onHandQuantity"]!.GetValue<decimal>());
        Assert.Equal(0m, stock["reservedQuantity"]!.GetValue<decimal>());
    }

    [Fact]
    public async Task CompletedReturnsFollowStockDisposition()
    {
        var s = await SetupAsync("inv-returns");
        using var client = fixture.Client(s.Owner.Token);
        await ReadAsync(await client.PostAsJsonAsync("/api/v1/inventory/stock-in", StockIn(s.WarehouseId, s.SkuId, 10m, 40m)), HttpStatusCode.Created);
        var orderId = await DraftAsync(client, s, 4m);
        await CompleteOrderAsync(client, orderId);
        var invoice = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{orderId}/invoices", new { }), HttpStatusCode.Created);
        Assert.Equal(6m, (await SkuStockAsync(client, s.SkuId))["onHandQuantity"]!.GetValue<decimal>());

        var created = await ReadAsync(await client.PostAsJsonAsync("/api/v1/returns", new
        {
            invoiceId = Id(invoice, "invoiceId"), reasonCode = "damaged", submit = true,
            items = new[] { new { invoiceItemId = Id(invoice["items"]![0]!, "invoiceItemId"), quantity = 4m } },
        }), HttpStatusCode.Created);
        var returnId = Id(created, "salesReturnId");
        var returnItemId = Id(created["items"]![0]!, "salesReturnItemId");
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/returns/{returnId}/approve", new { }), HttpStatusCode.OK);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/returns/{returnId}/customer-credit", new { amount = created["totalAmount"]!.GetValue<decimal>() }), HttpStatusCode.OK);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/returns/{returnId}/stock-dispositions", new
        {
            items = new object[]
            {
                new { salesReturnItemId = returnItemId, condition = "good", quantity = 1m },
                new { salesReturnItemId = returnItemId, condition = "damaged", quantity = 1m },
                new { salesReturnItemId = returnItemId, condition = "defective", quantity = 1m },
                new { salesReturnItemId = returnItemId, condition = "supplier_return", quantity = 1m },
            },
        }), HttpStatusCode.OK);
        // Nothing moves until the return is completed.
        Assert.Equal(6m, (await SkuStockAsync(client, s.SkuId))["onHandQuantity"]!.GetValue<decimal>());
        var completed = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/returns/{returnId}/complete", new { }), HttpStatusCode.OK);
        Assert.Equal("applied", completed["inventoryStatus"]!.GetValue<string>());

        // Good back to sellable, damaged and defective kept apart, supplier return in and out again.
        var stock = await SkuStockAsync(client, s.SkuId);
        Assert.Equal(7m, stock["onHandQuantity"]!.GetValue<decimal>());
        Assert.Equal(1m, stock["damagedQuantity"]!.GetValue<decimal>());
        Assert.Equal(1m, stock["defectiveQuantity"]!.GetValue<decimal>());
        Assert.Equal(9m, stock["totalQuantity"]!.GetValue<decimal>());
        var rows = (await GetAsync(client, $"/api/v1/inventory/transactions?salesReturnId={returnId}"))["items"]!.AsArray();
        Assert.Equal(5, rows.Count);
        Assert.All(rows, x => Assert.Equal(created["returnNumber"]!.GetValue<string>(), x!["referenceNumber"]!.GetValue<string>()));
        Assert.Single(rows, x => x!["transactionType"]!.GetValue<string>() == "supplier_return");
    }

    [Fact]
    public async Task TransfersAndAdjustmentsMoveStockOnlyThroughTheLedger()
    {
        var s = await SetupAsync("inv-transfer");
        using var client = fixture.Client(s.Owner.Token);
        var godown = Id(await ReadAsync(await client.PostAsJsonAsync("/api/v1/warehouses", new
        {
            warehouseCode = "godown-2", warehouseName = "Godown 2", city = "Pune", contactPhone = "+919800000000",
        }), HttpStatusCode.Created), "warehouseId");
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/v1/warehouses", new { warehouseCode = "GODOWN-2", warehouseName = "Duplicate" })).StatusCode);
        await ReadAsync(await client.PostAsJsonAsync("/api/v1/inventory/stock-in", StockIn(s.WarehouseId, s.SkuId, 10m, 40m)), HttpStatusCode.Created);

        // Transfer 3: deducted from the source and added to the destination together.
        var transfer = await ReadAsync(await client.PostAsJsonAsync("/api/v1/inventory/transfers", new
        {
            sourceWarehouseId = s.WarehouseId, destinationWarehouseId = godown, notes = "Weekend stock",
            items = new[] { new { productSkuId = s.SkuId, quantity = 3m } },
        }), HttpStatusCode.Created);
        Assert.Equal("completed", transfer["status"]!.GetValue<string>());
        Assert.StartsWith("TRF-", transfer["transferNumber"]!.GetValue<string>(), StringComparison.Ordinal);
        var perWarehouse = (await SkuStockAsync(client, s.SkuId))["warehouses"]!.AsArray();
        Assert.Equal(7m, perWarehouse.Single(x => Id(x!, "warehouseId") == s.WarehouseId)!["onHandQuantity"]!.GetValue<decimal>());
        Assert.Equal(3m, perWarehouse.Single(x => Id(x!, "warehouseId") == godown)!["onHandQuantity"]!.GetValue<decimal>());

        // Beyond available stock is refused; a pending transfer moves nothing and can be cancelled; history stays.
        await ExpectConflict(client.PostAsJsonAsync("/api/v1/inventory/transfers", new
        {
            sourceWarehouseId = godown, destinationWarehouseId = s.WarehouseId, items = new[] { new { productSkuId = s.SkuId, quantity = 4m } },
        }), "insufficient_stock");
        var pending = await ReadAsync(await client.PostAsJsonAsync("/api/v1/inventory/transfers", new
        {
            sourceWarehouseId = godown, destinationWarehouseId = s.WarehouseId, completeNow = false,
            items = new[] { new { productSkuId = s.SkuId, quantity = 1m } },
        }), HttpStatusCode.Created);
        Assert.Equal("pending", pending["status"]!.GetValue<string>());
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/inventory/transfers/{Id(pending, "warehouseTransferId")}/cancel", new { reason = "Not needed" }), HttpStatusCode.OK);
        await ExpectConflict(client.PostAsync($"/api/v1/inventory/transfers/{Id(pending, "warehouseTransferId")}/complete", null), "transfer_not_pending");
        Assert.Equal(2, (await GetAsync(client, "/api/v1/inventory/transfers"))["totalCount"]!.GetValue<int>());
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/warehouses/{godown}/deactivate", new { }), "warehouse_has_stock");

        // A decrease is sensitive: it waits for approval and changes nothing until approved.
        var decrease = await ReadAsync(await client.PostAsJsonAsync("/api/v1/inventory/adjustments", new
        {
            warehouseId = s.WarehouseId, productSkuId = s.SkuId, adjustmentType = "decrease", quantity = 2m, reason = "Counted short",
        }), HttpStatusCode.Created);
        Assert.Equal("pending_approval", decrease["status"]!.GetValue<string>());
        Assert.Equal(7m, OnHand(await SkuStockAsync(client, s.SkuId), s.WarehouseId));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/v1/inventory/adjustments/{Id(decrease, "inventoryAdjustmentId")}/reject", new { })).StatusCode);
        var approved = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/inventory/adjustments/{Id(decrease, "inventoryAdjustmentId")}/approve", new { remarks = "Checked" }), HttpStatusCode.OK);
        Assert.Equal("applied", approved["status"]!.GetValue<string>());
        Assert.Equal(-2m, approved["appliedQuantityChange"]!.GetValue<decimal>());
        Assert.Equal(5m, OnHand(await SkuStockAsync(client, s.SkuId), s.WarehouseId));
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/inventory/adjustments/{Id(decrease, "inventoryAdjustmentId")}/approve", new { }), "adjustment_not_pending");

        // An increase applies at once; a count sets the quantity; marking damaged moves good stock to damaged.
        var increase = await ReadAsync(await client.PostAsJsonAsync("/api/v1/inventory/adjustments", new
        {
            warehouseId = s.WarehouseId, productSkuId = s.SkuId, adjustmentType = "increase", quantity = 1m, unitCost = 40m, reason = "Found in store",
        }), HttpStatusCode.Created);
        Assert.Equal("applied", increase["status"]!.GetValue<string>());
        var count = await ReadAsync(await client.PostAsJsonAsync("/api/v1/inventory/adjustments", new
        {
            warehouseId = s.WarehouseId, productSkuId = s.SkuId, adjustmentType = "physical_count", countedQuantity = 8m, reason = "Monthly count",
        }), HttpStatusCode.Created);
        Assert.Equal(2m, count["appliedQuantityChange"]!.GetValue<decimal>());
        var damage = await ReadAsync(await client.PostAsJsonAsync("/api/v1/inventory/adjustments", new
        {
            warehouseId = s.WarehouseId, productSkuId = s.SkuId, adjustmentType = "mark_damaged", quantity = 1m, reason = "Water damage",
        }), HttpStatusCode.Created);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/inventory/adjustments/{Id(damage, "inventoryAdjustmentId")}/approve", new { }), HttpStatusCode.OK);
        var main = (await SkuStockAsync(client, s.SkuId))["warehouses"]!.AsArray().Single(x => Id(x!, "warehouseId") == s.WarehouseId)!;
        Assert.Equal(7m, main["onHandQuantity"]!.GetValue<decimal>());
        Assert.Equal(1m, main["damagedQuantity"]!.GetValue<decimal>());

        // Decreasing below zero is refused at approval time.
        var tooMuch = await ReadAsync(await client.PostAsJsonAsync("/api/v1/inventory/adjustments", new
        {
            warehouseId = s.WarehouseId, productSkuId = s.SkuId, adjustmentType = "decrease", quantity = 50m, reason = "Typo test",
        }), HttpStatusCode.Created);
        await ExpectConflict(client.PostAsJsonAsync($"/api/v1/inventory/adjustments/{Id(tooMuch, "inventoryAdjustmentId")}/approve", new { }), "insufficient_stock");

        // Permissions: sales staff can view stock but not move it.
        var staff = await fixture.CreateUserAsync("inv-staff");
        await fixture.AddMemberAsync(s.Owner.TenantId, staff.UserId, "sales_staff");
        using var staffClient = fixture.Client(fixture.Token(staff, s.Owner.TenantId, s.Owner.ShopId));
        await GetAsync(staffClient, "/api/v1/inventory/stock");
        Assert.Equal(HttpStatusCode.Forbidden, (await staffClient.PostAsJsonAsync("/api/v1/inventory/stock-in", StockIn(s.WarehouseId, s.SkuId, 1m, 1m))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staffClient.GetAsync("/api/v1/inventory/valuation")).StatusCode);

        // The full movement history is kept.
        var all = await GetAsync(client, $"/api/v1/inventory/transactions?productSkuId={s.SkuId}&pageSize=200");
        Assert.Equal(["damage", "damage", "stock_adjustment", "stock_adjustment", "stock_adjustment", "stock_in", "warehouse_transfer", "warehouse_transfer"],
            all["items"]!.AsArray().Select(x => x!["transactionType"]!.GetValue<string>()).Order());
    }

    [Fact]
    public async Task LowStockRaisesOneOutboxEventThatTheWorkerDispatches()
    {
        var s = await SetupAsync("inv-low");
        using var client = fixture.Client(s.Owner.Token);
        await ReadAsync(await client.PostAsJsonAsync("/api/v1/inventory/stock-in", StockIn(s.WarehouseId, s.SkuId, 8m, 40m)), HttpStatusCode.Created);
        await ReadAsync(await client.PutAsJsonAsync("/api/v1/inventory/thresholds", new
        {
            items = new[] { new { productSkuId = s.SkuId, warehouseId = s.WarehouseId, minimumQuantity = 5m } },
        }), HttpStatusCode.OK);
        Assert.Equal(0, (await GetAsync(client, "/api/v1/inventory/low-stock"))["totalCount"]!.GetValue<int>());

        // 8 → 4 crosses the threshold once; 4 → 3 stays low without a second event.
        await DeductAsync(client, s, 4m);
        await DeductAsync(client, s, 1m);
        var low = await GetAsync(client, "/api/v1/inventory/low-stock");
        Assert.True(Assert.Single(low["items"]!.AsArray())!["isLowStock"]!.GetValue<bool>());
        var dashboard = await GetAsync(client, "/api/v1/inventory/dashboard");
        Assert.Equal(1, dashboard["lowStockCount"]!.GetValue<int>());
        Assert.Equal(3m, dashboard["onHandQuantity"]!.GetValue<decimal>());
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM outbox_messages WHERE tenant_id = '{s.Owner.TenantId}' AND event_type = 'inventory.low_stock'"));

        // The worker claims it through the outbox functions (as the application role, without tenant context).
        var handled = new List<OutboxMessage>();
        await using (var db = new VyaparDbContext(new DbContextOptionsBuilder<VyaparDbContext>().UseNpgsql(ApiTestFixture.AppConnectionString).Options, new TenantContext()))
        {
            var dispatcher = new OutboxDispatcher(new OutboxStore(db), [new RecordingHandler(handled)], Microsoft.Extensions.Options.Options.Create(new Vyapar.Infrastructure.Configuration.OutboxOptions()), new Vyapar.Infrastructure.Configuration.WorkerIdentity(), NullLogger<OutboxDispatcher>.Instance);
            while (await dispatcher.DispatchAsync(100, CancellationToken.None) > 0) { }
        }
        var message = Assert.Single(handled, x => x.TenantId == s.Owner.TenantId);
        Assert.Contains(s.SkuId.ToString(), message.Payload, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1L, await Scalar<long>($"SELECT count(*) FROM outbox_messages WHERE tenant_id = '{s.Owner.TenantId}' AND event_type = 'inventory.low_stock' AND processed_at IS NOT NULL AND status = 'processed'"));
    }

    [Fact]
    public async Task ValuationReplaysFifoAndWeightedAverageCosts()
    {
        var s = await SetupAsync("inv-value", requireApproval: false);
        using var client = fixture.Client(s.Owner.Token);
        var godown = Id(await ReadAsync(await client.PostAsJsonAsync("/api/v1/warehouses", new { warehouseCode = "G2", warehouseName = "Godown" }), HttpStatusCode.Created), "warehouseId");
        await ReadAsync(await client.PostAsJsonAsync("/api/v1/inventory/stock-in", StockIn(s.WarehouseId, s.SkuId, 10m, 10m)), HttpStatusCode.Created);
        await ReadAsync(await client.PostAsJsonAsync("/api/v1/inventory/stock-in", StockIn(s.WarehouseId, s.SkuId, 10m, 20m)), HttpStatusCode.Created);
        await DeductAsync(client, s, 15m);

        // FIFO: 5 left from the 20.00 layer = 100.00. Weighted average: 15.00 × 5 = 75.00. Sales prices play no part.
        var value = await GetAsync(client, "/api/v1/inventory/valuation");
        Assert.Equal("weighted_average", value["method"]!.GetValue<string>());
        Assert.Equal(5m, value["totalQuantity"]!.GetValue<decimal>());
        Assert.Equal(100m, value["totalFifoValue"]!.GetValue<decimal>());
        Assert.Equal(75m, value["totalWeightedAverageValue"]!.GetValue<decimal>());
        Assert.Equal(75m, value["totalValue"]!.GetValue<decimal>());

        // A transfer carries cost with it; the configured method picks the headline value.
        await ReadAsync(await client.PostAsJsonAsync("/api/v1/inventory/transfers", new
        {
            sourceWarehouseId = s.WarehouseId, destinationWarehouseId = godown, items = new[] { new { productSkuId = s.SkuId, quantity = 2m } },
        }), HttpStatusCode.Created);
        await ReadAsync(await client.PutAsJsonAsync("/api/v1/inventory/settings", InventorySettings(true, method: "fifo", approval: false, defaultWarehouse: s.WarehouseId)), HttpStatusCode.OK);
        var godownValue = await GetAsync(client, $"/api/v1/inventory/valuation?warehouseId={godown}");
        Assert.Equal("fifo", godownValue["method"]!.GetValue<string>());
        var row = Assert.Single(godownValue["rows"]!.AsArray())!;
        Assert.Equal(40m, row["fifoValue"]!.GetValue<decimal>());
        Assert.Equal(30m, row["weightedAverageValue"]!.GetValue<decimal>());
        Assert.Equal(20m, row["unitCost"]!.GetValue<decimal>());
        Assert.Equal(100m, (await GetAsync(client, "/api/v1/inventory/valuation"))["totalValue"]!.GetValue<decimal>());

        // History stays accurate: nothing was held yesterday.
        var yesterday = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-2).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(0m, (await GetAsync(client, $"/api/v1/inventory/valuation?asOf={yesterday}"))["totalValue"]!.GetValue<decimal>());
    }

    [Fact]
    public async Task ConcurrentStockOperationsKeepBalancesExact()
    {
        var s = await SetupAsync("inv-race");
        using var client = fixture.Client(s.Owner.Token);
        await ReadAsync(await client.PostAsJsonAsync("/api/v1/inventory/stock-in", StockIn(s.WarehouseId, s.SkuId, 5m, 10m)), HttpStatusCode.Created);

        // Two orders of 3 against 5 available: exactly one confirmation succeeds.
        var a = await DraftAsync(client, s, 3m);
        var b = await DraftAsync(client, s, 3m);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{a}/submit", new { }), HttpStatusCode.OK);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{b}/submit", new { }), HttpStatusCode.OK);
        using var c1 = fixture.Client(s.Owner.Token);
        using var c2 = fixture.Client(s.Owner.Token);
        var confirmations = await Task.WhenAll(
            c1.PostAsJsonAsync($"/api/v1/orders/{a}/confirm", new { remark = "A" }),
            c2.PostAsJsonAsync($"/api/v1/orders/{b}/confirm", new { remark = "B" }));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], confirmations.Select(x => x.StatusCode).Order());
        foreach (var response in confirmations) response.Dispose();
        Assert.Equal(3m, (await SkuStockAsync(client, s.SkuId))["reservedQuantity"]!.GetValue<decimal>());

        // Ten parallel receipts all land; the ledger and the stock row agree.
        var receipts = await Task.WhenAll(Enumerable.Range(0, 10).Select(async _ =>
        {
            using var c = fixture.Client(s.Owner.Token);
            using var response = await c.PostAsJsonAsync("/api/v1/inventory/stock-in", StockIn(s.WarehouseId, s.SkuId, 1m, 10m));
            return response.StatusCode;
        }));
        Assert.All(receipts, x => Assert.Equal(HttpStatusCode.Created, x));
        Assert.Equal(15m, (await SkuStockAsync(client, s.SkuId))["onHandQuantity"]!.GetValue<decimal>());
        Assert.Equal(15m, await Scalar<decimal>($"SELECT sum(quantity) FROM inventory_transactions WHERE product_sku_id = '{s.SkuId}' AND stock_bucket = 'on_hand'"));
    }

    [Fact]
    public async Task InventoryIsIsolatedAndCannotChangeOutsideTheLedger()
    {
        var s = await SetupAsync("inv-iso");
        var other = await SetupAsync("inv-iso-other");
        using var client = fixture.Client(s.Owner.Token);
        using var otherClient = fixture.Client(other.Owner.Token);
        await ReadAsync(await client.PostAsJsonAsync("/api/v1/inventory/stock-in", StockIn(s.WarehouseId, s.SkuId, 5m, 10m)), HttpStatusCode.Created);

        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync($"/api/v1/warehouses/{s.WarehouseId}")).StatusCode);
        Assert.Equal(0, (await GetAsync(otherClient, "/api/v1/inventory/stock"))["totalCount"]!.GetValue<int>());
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.PostAsJsonAsync("/api/v1/inventory/stock-in", StockIn(s.WarehouseId, other.SkuId, 1m, 1m))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.PostAsJsonAsync("/api/v1/inventory/stock-in", StockIn(other.WarehouseId, s.SkuId, 1m, 1m))).StatusCode);

        // The application role sees only its own tenant's rows.
        await using (var connection = new NpgsqlConnection(ApiTestFixture.AppConnectionString))
        {
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            await new NpgsqlCommand($"SELECT set_config('app.current_tenant_id', '{other.Owner.TenantId}', true)", connection, transaction).ExecuteNonQueryAsync();
            Assert.Equal(0L, (long)(await new NpgsqlCommand($"SELECT count(*) FROM inventory_transactions WHERE tenant_id = '{s.Owner.TenantId}'", connection, transaction).ExecuteScalarAsync())!);
        }

        // History is immutable, and stock cannot be changed without a matching transaction.
        var history = await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(
            $"UPDATE inventory_transactions SET quantity = 50 WHERE product_sku_id = '{s.SkuId}'"));
        Assert.StartsWith("UPDATE on inventory_transactions is not allowed", history.MessageText, StringComparison.Ordinal);
        var direct = await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(
            $"UPDATE inventory_stock SET on_hand_quantity = 50 WHERE product_sku_id = '{s.SkuId}'"));
        Assert.StartsWith("inventory_ledger_mismatch", direct.MessageText, StringComparison.Ordinal);
        Assert.Equal(5m, (await SkuStockAsync(client, s.SkuId))["onHandQuantity"]!.GetValue<decimal>());
    }

    // ---- helpers ----

    private sealed record Setup(OnboardedOwner Owner, Guid CustomerId, Guid SkuId, Guid WarehouseId)
    {
        public Guid WarehouseOrEmpty => WarehouseId;
    }

    private sealed class RecordingHandler(List<OutboxMessage> handled) : IOutboxMessageHandler
    {
        public string EventType => OutboxEventTypes.LowStock;

        public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
        {
            handled.Add(message);
            return Task.CompletedTask;
        }
    }

    private static object InventorySettings(
        bool enabled, bool allowNegative = false, bool reserve = true, bool approval = true, string method = "weighted_average", Guid? defaultWarehouse = null) => new
    {
        inventoryEnabled = enabled, allowNegativeStock = allowNegative, lowStockAlertsEnabled = true,
        reserveStockOnConfirmation = reserve, requireAdjustmentApproval = approval, stockValuationMethod = method, defaultWarehouseId = defaultWarehouse,
    };

    private static object StockIn(Guid warehouseId, Guid skuId, decimal quantity, decimal unitCost) => new
    {
        warehouseId, items = new[] { new { productSkuId = skuId, quantity, unitCost } },
    };

    private static async Task<JsonNode> SkuStockAsync(HttpClient client, Guid skuId) => await GetAsync(client, $"/api/v1/inventory/stock/skus/{skuId}");

    private static decimal OnHand(JsonNode skuStock, Guid warehouseId) =>
        skuStock["warehouses"]!.AsArray().Single(x => Id(x!, "warehouseId") == warehouseId)!["onHandQuantity"]!.GetValue<decimal>();

    private static async Task<Guid> DraftAsync(HttpClient client, Setup s, decimal quantity) =>
        Id(await ReadAsync(await client.PostAsJsonAsync("/api/v1/orders", new
        {
            customerId = s.CustomerId, fulfillmentType = "collection", placeOfSupplyState = "Maharashtra",
            items = new[] { new { productSkuId = s.SkuId, quantity } },
        }), HttpStatusCode.Created), "orderId");

    private static async Task ConfirmAsync(HttpClient client, Guid orderId)
    {
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{orderId}/submit", new { }), HttpStatusCode.OK);
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/orders/{orderId}/confirm", new { remark = "OK" }), HttpStatusCode.OK);
    }

    private static async Task<Guid> OrderAsync(HttpClient client, Setup s, decimal quantity) => await DraftAsync(client, s, quantity);

    /// <summary>Confirms (optionally) and collects a normal order: processing → ready → completed.</summary>
    private static async Task CompleteOrderAsync(HttpClient client, Guid orderId, bool confirm = true)
    {
        if (confirm) await ConfirmAsync(client, orderId);
        await ReadAsync(await client.PutAsync($"/api/v1/orders/{orderId}/status/processing", JsonContent.Create(new { })), HttpStatusCode.OK);
        await ReadAsync(await client.PutAsync($"/api/v1/orders/{orderId}/status/ready_for_collection", JsonContent.Create(new { })), HttpStatusCode.OK);
        await ReadAsync(await client.PutAsync($"/api/v1/orders/{orderId}/status/completed", JsonContent.Create(new { })), HttpStatusCode.OK);
    }

    /// <summary>Sells quantity through a completed order.</summary>
    private static async Task DeductAsync(HttpClient client, Setup s, decimal quantity) =>
        await CompleteOrderAsync(client, await DraftAsync(client, s, quantity));

    private async Task<Setup> SetupAsync(string label, bool enable = true, bool partialFulfillment = false, bool requireApproval = true)
    {
        var owner = await fixture.OnboardAsync(label);
        using var client = fixture.Client(owner.Token);
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/shops/{owner.ShopId}/settings", new
        {
            general = new { displayName = "Stock Kirana", defaultLanguage = "en", timeZone = "Asia/Kolkata", dateFormat = "dd-MM-yyyy", currencyCode = "INR" },
            billing = new { invoiceFooterText = "Thank you", showLogoOnInvoice = false, defaultPaymentTermsDays = 7 },
            tax = new { gstEnabled = true, gstCalculationMode = "exclusive", businessGstin = "27AAPFU0939F1ZV" },
            orders = new { orderNumberPrefix = "ORD-", priceLockMode = "at_confirmation", requireOwnerConfirmation = true, allowPartialFulfillment = partialFulfillment },
            inventory = new { inventoryEnabled = false, allowNegativeStock = false },
        }), HttpStatusCode.OK);
        var warehouseId = Guid.Empty;
        if (enable)
        {
            var settings = await ReadAsync(await client.PutAsJsonAsync("/api/v1/inventory/settings", InventorySettings(true, approval: requireApproval)), HttpStatusCode.OK);
            warehouseId = Id(settings, "defaultWarehouseId");
        }
        var customerId = Id(await ReadAsync(await client.PostAsJsonAsync("/api/v1/customers", new
        {
            customerName = "Stock Traders", mobileNumber = "+919811100002", customerTypeId = RetailType, billingAddressLine1 = "7 Market Road",
            city = "Pune", state = "Maharashtra", country = "India", pinCode = "411002",
        }), HttpStatusCode.Created), "customerId");
        var category = await ReadAsync(await client.PostAsJsonAsync("/api/v1/product-categories", new { categoryName = "Stock Grains" }), HttpStatusCode.Created);
        var productId = Id(await ReadAsync(await client.PostAsJsonAsync("/api/v1/products", new
        {
            productName = "Stock Rice", productCategoryId = Id(category, "productCategoryId"), baseUnitId = Kg,
        }), HttpStatusCode.Created), "productId");
        var packaging = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/products/{productId}/packaging", new
        {
            packagingType = "fixed", sellingUnitId = Packet, packQuantity = 1m, packUnitId = Kg,
        }), HttpStatusCode.Created);
        var skuId = Id(await ReadAsync(await client.PostAsJsonAsync($"/api/v1/products/{productId}/skus", new
        {
            productPackagingOptionId = Id(packaging, "productPackagingOptionId"), skuCode = "STK-RICE-1KG",
        }), HttpStatusCode.Created), "productSkuId");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata")).DateTime);
        var rate = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/shops/{owner.ShopId}/gst/rates", new
        {
            rateCode = "STK5", rateName = "Five", ratePercentage = 5m, effectiveFrom = today.AddDays(-30), effectiveTo = (DateOnly?)null,
        }), HttpStatusCode.Created);
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/shops/{owner.ShopId}/gst/products/{productId}/configurations", new
        {
            productSkuId = skuId, gstTaxRateId = Id(rate, "gstTaxRateId"), isTaxExempt = false, hsnSacCode = "100630",
        }), HttpStatusCode.OK);
        var priceList = await ReadAsync(await client.PostAsJsonAsync("/api/v1/price-lists", new
        {
            priceListName = "Stock retail", priceListType = "retail", isDefault = true,
        }), HttpStatusCode.Created);
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/price-lists/{Id(priceList, "priceListId")}/items", new
        {
            productSkuId = skuId, sellingPrice = 100m, reason = "Launch price",
        }), HttpStatusCode.OK);
        return new Setup(owner, customerId, skuId, warehouseId);
    }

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

    private static Guid Id(JsonNode node, string property) => node[property]!.GetValue<Guid>();
}
