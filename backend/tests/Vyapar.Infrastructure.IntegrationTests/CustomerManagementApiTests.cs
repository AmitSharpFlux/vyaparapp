using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using ClosedXML.Excel;
using Npgsql;
using Vyapar.Domain.Validation;
using static Vyapar.Infrastructure.IntegrationTests.ApiJson;

namespace Vyapar.Infrastructure.IntegrationTests;

/// <summary>Customer module through the real HTTP pipeline, with PostgreSQL RLS enforced (non-superuser app role).</summary>
[Collection(ApiTestGroup.Name)]
public sealed class CustomerManagementApiTests(ApiTestFixture fixture)
{
    private static readonly Guid Retail = Guid.Parse("00000000-0000-0000-0000-000000002001");
    private static readonly Guid Wholesale = Guid.Parse("00000000-0000-0000-0000-000000002002");

    [Fact]
    public async Task CustomersAreCreatedNormalizedAndUpdated()
    {
        var owner = await fixture.OnboardAsync("cust-owner");
        using var client = fixture.Client(owner.Token);

        var types = await GetArrayAsync(client, "/api/v1/customers/types");
        Assert.Equal(["Retail Customer", "Wholesale Customer", "Regular Customer", "Distributor", "Business Customer"], types.Select(t => t!["typeName"]!.GetValue<string>()));

        var created = await ReadAsync(await client.PostAsJsonAsync("/api/v1/customers", Customer("Asha  Traders", "098765 43210", gstin: Gstin("AAPFU0939F"), pan: "aapfu0939f", delivery: true)), HttpStatusCode.Created);
        var id = created["customerId"]!.GetValue<Guid>();
        Assert.Equal("CUS-000001", created["customerCode"]!.GetValue<string>());
        Assert.Equal("+919876543210", created["mobileNumber"]!.GetValue<string>());
        Assert.Equal("AAPFU0939F", created["panNumber"]!.GetValue<string>());
        Assert.True(created["isInCurrentShop"]!.GetValue<bool>());
        Assert.False(created["credit"]!["creditAllowed"]!.GetValue<bool>());
        var delivery = Assert.Single(created["deliveryAddresses"]!.AsArray());
        Assert.True(delivery!["isDefault"]!.GetValue<bool>());

        var updated = await ReadAsync(await client.PutAsJsonAsync($"/api/v1/customers/{id}", Customer("Asha Traders Pvt", "+91 98765 43210", type: Wholesale, whatsApp: "9123456789")), HttpStatusCode.OK);
        Assert.Equal("Asha Traders Pvt", updated["customerName"]!.GetValue<string>());
        Assert.Equal("wholesale_customer", updated["customerType"]!["typeCode"]!.GetValue<string>());
        Assert.Equal("+919123456789", updated["whatsAppNumber"]!.GetValue<string>());
        Assert.Null(updated["gstin"]);
        Assert.Equal("CUS-000001", updated["customerCode"]!.GetValue<string>());

        var invalid = await ReadAsync(await client.PostAsJsonAsync("/api/v1/customers", Customer("Bad", "12345", gstin: "27AAPFU0939F1ZA", pinCode: "012345", type: Guid.NewGuid())), HttpStatusCode.BadRequest);
        var errors = invalid["errors"]!.AsObject().Select(e => e.Key).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(["CustomerTypeId", "Gstin", "MobileNumber", "PinCode"], errors);

        var deactivated = await ReadAsync(await client.PutAsJsonAsync($"/api/v1/customers/{id}/activation", new { isActive = false }), HttpStatusCode.OK);
        Assert.False(deactivated["isActive"]!.GetValue<bool>());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/customers/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task SearchPaginatesSortsFiltersAndScopesToShop()
    {
        var owner = await fixture.OnboardAsync("cust-search");
        using var client = fixture.Client(owner.Token);
        for (var i = 1; i <= 25; i++)
        {
            var gstin = i == 7 ? Gstin("ABCDE1234F") : null;
            await ReadAsync(await client.PostAsJsonAsync("/api/v1/customers", Customer($"Customer {i:00}", $"98000{i:00000}", type: i % 2 == 0 ? Wholesale : Retail, gstin: gstin, pinCode: $"4110{i:00}")), HttpStatusCode.Created);
        }

        var page3 = await GetAsync(client, "/api/v1/customers?pageSize=10&page=3");
        Assert.Equal(25, page3["totalCount"]!.GetValue<int>());
        Assert.Equal(3, page3["totalPages"]!.GetValue<int>());
        Assert.Equal(5, page3["items"]!.AsArray().Count);
        Assert.Equal("Customer 21", page3["items"]![0]!["customerName"]!.GetValue<string>());

        var desc = await GetAsync(client, "/api/v1/customers?sortBy=code&sortDirection=desc&pageSize=1");
        Assert.Equal("CUS-000025", desc["items"]![0]!["customerCode"]!.GetValue<string>());

        Assert.Equal(12, (await GetAsync(client, $"/api/v1/customers?customerTypeId={Wholesale}"))["totalCount"]!.GetValue<int>());
        Assert.Equal("Customer 07", Single(await GetAsync(client, "/api/v1/customers?search=ABCDE1234"))["customerName"]!.GetValue<string>());
        Assert.Equal("Customer 13", Single(await GetAsync(client, "/api/v1/customers?search=CUS-000013"))["customerName"]!.GetValue<string>());
        Assert.Equal("Customer 18", Single(await GetAsync(client, "/api/v1/customers?search=98000%2000018"))["customerName"]!.GetValue<string>());
        Assert.Equal(10, (await GetAsync(client, "/api/v1/customers?search=customer%201"))["totalCount"]!.GetValue<int>()); // Customer 10-19
        Assert.Equal(0, (await GetAsync(client, "/api/v1/customers?search=%25"))["totalCount"]!.GetValue<int>()); // LIKE wildcards are literal

        var firstId = Single(await GetAsync(client, "/api/v1/customers?search=Customer%2001"))["customerId"]!.GetValue<Guid>();
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/customers/{firstId}/activation", new { isActive = false }), HttpStatusCode.OK);
        Assert.Equal(24, (await GetAsync(client, "/api/v1/customers?isActive=true"))["totalCount"]!.GetValue<int>());
        Assert.Equal(1, (await GetAsync(client, "/api/v1/customers?isActive=false"))["totalCount"]!.GetValue<int>());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/customers?pageSize=500")).StatusCode);

        // Customers belong to the shop they were created in; other shops see them only with scope=all or after linking.
        var branch = await ReadAsync(await client.PostAsJsonAsync("/api/v1/shops", ShopTestData.Create(shopName: "Branch")), HttpStatusCode.Created);
        var session = await ReadAsync(await client.PostAsync($"/api/v1/shops/{branch["shopId"]}/select", null), HttpStatusCode.OK);
        using var branchClient = fixture.Client(session["accessToken"]!.GetValue<string>());
        Assert.Equal(0, (await GetAsync(branchClient, "/api/v1/customers"))["totalCount"]!.GetValue<int>());
        Assert.Equal(25, (await GetAsync(branchClient, "/api/v1/customers?scope=all"))["totalCount"]!.GetValue<int>());
        var linked = await ReadAsync(await branchClient.PostAsync($"/api/v1/customers/{firstId}/link-current-shop", null), HttpStatusCode.OK);
        Assert.Equal(2, linked["shopCount"]!.GetValue<int>());
        Assert.Equal(1, (await GetAsync(branchClient, "/api/v1/customers"))["totalCount"]!.GetValue<int>());
    }

    [Fact]
    public async Task ConcurrentCreatesGetUniqueSequentialCodes()
    {
        var owner = await fixture.OnboardAsync("cust-concurrent");
        var tasks = Enumerable.Range(1, 8).Select(async i =>
        {
            using var client = fixture.Client(owner.Token);
            return await ReadAsync(await client.PostAsJsonAsync("/api/v1/customers", Customer($"Parallel {i}", $"97000{i:00000}", pinCode: $"4000{i:00}")), HttpStatusCode.Created);
        });
        var codes = (await Task.WhenAll(tasks)).Select(c => c["customerCode"]!.GetValue<string>()).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(Enumerable.Range(1, 8).Select(i => $"CUS-{i:000000}"), codes);
    }

    [Fact]
    public async Task PossibleDuplicatesAreReportedAndNeedConfirmation()
    {
        var owner = await fixture.OnboardAsync("cust-dupes");
        using var client = fixture.Client(owner.Token);
        var original = await ReadAsync(await client.PostAsJsonAsync("/api/v1/customers", Customer("Ramesh Kumar", "+919876500001", whatsApp: "9876500002", gstin: Gstin("AAPFU0939F"), pinCode: "411001", email: "ramesh@example.com")), HttpStatusCode.Created);
        var originalId = original["customerId"]!.GetValue<Guid>();

        // Same mobile in another format: blocked with 409 until confirmed. Never merged.
        var conflict = await ReadAsync(await client.PostAsJsonAsync("/api/v1/customers", Customer("R. Kumar", "09876500001", pinCode: "560001")), HttpStatusCode.Conflict);
        Assert.Equal("possible_duplicate", conflict["code"]!.GetValue<string>());
        var match = Assert.Single(conflict["details"]!.AsArray());
        Assert.Equal(originalId, match!["customerId"]!.GetValue<Guid>());
        Assert.Contains("mobile_number", match["reasons"]!.AsArray().Select(r => r!.GetValue<string>()));
        var confirmed = await ReadAsync(await client.PostAsJsonAsync("/api/v1/customers", Customer("R. Kumar", "09876500001", pinCode: "560001", confirm: true)), HttpStatusCode.Created);
        Assert.NotEqual(originalId, confirmed["customerId"]!.GetValue<Guid>());

        Assert.Equal(["whatsapp_number"], await Reasons(client, new { mobileNumber = "9000000001", whatsAppNumber = "+91 98765 00002" }, originalId));
        Assert.Equal(["mobile_number"], await Reasons(client, new { mobileNumber = "9000000001", alternateMobileNumber = "9876500002" }, originalId));
        Assert.Equal(["gstin"], await Reasons(client, new { gstin = Gstin("AAPFU0939F").ToLowerInvariant() }, originalId));
        Assert.Equal(["name_and_contact"], await Reasons(client, new { customerName = "  ramesh   KUMAR ", pinCode = "411001" }, originalId));
        Assert.Equal(["name_and_contact"], await Reasons(client, new { customerName = "Ramesh Kumar", email = "RAMESH@example.com" }, originalId));
        Assert.Empty(await Reasons(client, new { customerName = "Ramesh Kumar", pinCode = "110001" }, originalId)); // a common name alone is not a duplicate

        // Editing a customer never flags the customer itself; only the confirmed look-alike is reported.
        var edit = await ReadAsync(await client.PutAsJsonAsync($"/api/v1/customers/{originalId}", Customer("Ramesh Kumar", "+919876500001", whatsApp: "9876500002", pinCode: "411001", email: "ramesh@example.com")), HttpStatusCode.Conflict);
        Assert.Equal(confirmed["customerId"]!.GetValue<Guid>(), Assert.Single(edit["details"]!.AsArray())!["customerId"]!.GetValue<Guid>());
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/v1/customers/{originalId}", Customer("Ramesh Kumar", "+919876500001", whatsApp: "9876500002", pinCode: "411001", email: "ramesh@example.com", confirm: true))).StatusCode);
    }

    [Fact]
    public async Task DeliveryAddressesSupportMultipleAndOneDefault()
    {
        var owner = await fixture.OnboardAsync("cust-address");
        using var client = fixture.Client(owner.Token);
        var id = (await ReadAsync(await client.PostAsJsonAsync("/api/v1/customers", Customer("Address Test", "9811111111")), HttpStatusCode.Created))["customerId"]!.GetValue<Guid>();
        var url = $"/api/v1/customers/{id}/addresses";

        var home = await ReadAsync(await client.PostAsJsonAsync(url, Address("Home", "411001")), HttpStatusCode.Created);
        Assert.True(home["isDefault"]!.GetValue<bool>()); // first address is the default
        var shop = await ReadAsync(await client.PostAsJsonAsync(url, Address("Shop", "411002")), HttpStatusCode.Created);
        Assert.False(shop["isDefault"]!.GetValue<bool>());
        var godown = await ReadAsync(await client.PostAsJsonAsync(url, Address("Godown", "411003", isDefault: true)), HttpStatusCode.Created);
        Assert.True(godown["isDefault"]!.GetValue<bool>());

        var list = await GetArrayAsync(client, url);
        Assert.Equal(3, list.Count);
        Assert.Equal("Godown", list[0]!["label"]!.GetValue<string>());
        Assert.Single(list, a => a!["isDefault"]!.GetValue<bool>());

        var afterDefault = await ReadAsync(await client.PutAsync($"{url}/{shop["customerAddressId"]}/default", null), HttpStatusCode.OK);
        Assert.Equal("Shop", afterDefault[0]!["label"]!.GetValue<string>());

        var edited = await ReadAsync(await client.PutAsJsonAsync($"{url}/{home["customerAddressId"]}", Address("Home (new)", "411009")), HttpStatusCode.OK);
        Assert.Equal("411009", edited["pinCode"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"{url}/{home["customerAddressId"]}", Address("Bad", "12"))).StatusCode);

        // Deleting the default promotes the oldest remaining address.
        var afterDelete = await ReadAsync(await client.DeleteAsync($"{url}/{shop["customerAddressId"]}"), HttpStatusCode.OK);
        Assert.Equal(2, afterDelete.AsArray().Count);
        Assert.Equal(home["customerAddressId"]!.GetValue<Guid>(), afterDelete[0]!["customerAddressId"]!.GetValue<Guid>());
        Assert.True(afterDelete[0]!["isDefault"]!.GetValue<bool>());
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"{url}/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task CreditSettingsAreValidatedAndRestricted()
    {
        var owner = await fixture.OnboardAsync("cust-credit");
        using var client = fixture.Client(owner.Token);
        var id = (await ReadAsync(await client.PostAsJsonAsync("/api/v1/customers", Customer("Credit Test", "9822222222")), HttpStatusCode.Created))["customerId"]!.GetValue<Guid>();
        var url = $"/api/v1/customers/{id}/credit";

        var initial = await GetAsync(client, url);
        Assert.False(initial["creditAllowed"]!.GetValue<bool>());
        Assert.False(initial["isConfigured"]!.GetValue<bool>());

        Assert.NotNull((await ReadAsync(await client.PutAsJsonAsync(url, new { creditAllowed = true, creditLimit = -1, paymentDueDays = 15 }), HttpStatusCode.BadRequest))["errors"]!["CreditLimit"]);
        Assert.NotNull((await ReadAsync(await client.PutAsJsonAsync(url, new { creditAllowed = true, creditLimit = 0, paymentDueDays = 15 }), HttpStatusCode.BadRequest))["errors"]!["CreditLimit"]);
        Assert.NotNull((await ReadAsync(await client.PutAsJsonAsync(url, new { creditAllowed = true, creditLimit = 10.555, paymentDueDays = 15 }), HttpStatusCode.BadRequest))["errors"]!["CreditLimit"]);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(url, new { creditAllowed = true, creditLimit = 100, paymentDueDays = 400 })).StatusCode);

        var saved = await ReadAsync(await client.PutAsJsonAsync(url, new { creditAllowed = true, creditLimit = 25000.50m, paymentDueDays = 30, creditNotes = "Pays monthly" }), HttpStatusCode.OK);
        Assert.Equal(25000.50m, saved["creditLimit"]!.GetValue<decimal>());
        Assert.Equal("Pays monthly", saved["creditNotes"]!.GetValue<string>());

        // Sales staff can view customers but cannot change credit, and never see internal credit notes.
        var staff = await fixture.CreateUserAsync("sales");
        await fixture.AddMemberAsync(owner.TenantId, staff.UserId, "sales_staff");
        using var staffClient = fixture.Client(fixture.Token(staff, owner.TenantId, owner.ShopId));
        var staffView = await GetAsync(staffClient, url);
        Assert.True(staffView["creditAllowed"]!.GetValue<bool>());
        Assert.Null(staffView["creditNotes"]);
        Assert.Null((await GetAsync(staffClient, $"/api/v1/customers/{id}"))["credit"]!["creditNotes"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await staffClient.PutAsJsonAsync(url, new { creditAllowed = false, creditLimit = 0, paymentDueDays = 0 })).StatusCode);
    }

    [Fact]
    public async Task PermissionsRestrictCustomerOperations()
    {
        var owner = await fixture.OnboardAsync("cust-perms");
        using var ownerClient = fixture.Client(owner.Token);
        var id = (await ReadAsync(await ownerClient.PostAsJsonAsync("/api/v1/customers", Customer("Perm Test", "9833333333")), HttpStatusCode.Created))["customerId"]!.GetValue<Guid>();

        var cashier = await fixture.CreateUserAsync("cashier");
        var inventory = await fixture.CreateUserAsync("inventory");
        var sales = await fixture.CreateUserAsync("sales");
        var manager = await fixture.CreateUserAsync("manager");
        await fixture.AddMemberAsync(owner.TenantId, cashier.UserId, "cashier");
        await fixture.AddMemberAsync(owner.TenantId, inventory.UserId, "inventory_manager");
        await fixture.AddMemberAsync(owner.TenantId, sales.UserId, "sales_staff");
        await fixture.AddMemberAsync(owner.TenantId, manager.UserId, "shop_manager");

        using var cashierClient = fixture.Client(fixture.Token(cashier, owner.TenantId, owner.ShopId));
        Assert.Equal(HttpStatusCode.OK, (await cashierClient.GetAsync("/api/v1/customers")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cashierClient.GetAsync($"/api/v1/customers/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashierClient.PostAsJsonAsync("/api/v1/customers", Customer("X", "9844444444"))).StatusCode);

        using var inventoryClient = fixture.Client(fixture.Token(inventory, owner.TenantId, owner.ShopId));
        Assert.Equal(HttpStatusCode.Forbidden, (await inventoryClient.GetAsync("/api/v1/customers")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await inventoryClient.GetAsync($"/api/v1/customers/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await inventoryClient.PostAsJsonAsync("/api/v1/customers", Customer("Y", "9844444445"))).StatusCode);

        using var salesClient = fixture.Client(fixture.Token(sales, owner.TenantId, owner.ShopId));
        Assert.Equal(HttpStatusCode.Created, (await salesClient.PostAsJsonAsync("/api/v1/customers", Customer("Sales Made", "9855555555"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await salesClient.PutAsJsonAsync($"/api/v1/customers/{id}", Customer("Perm Test 2", "9833333333"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await salesClient.GetAsync("/api/v1/customers/export?format=csv")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await salesClient.PostAsync("/api/v1/customers/import", Csv("CustomerName\nX"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await salesClient.GetAsync("/api/v1/customers/import/template")).StatusCode);

        using var managerClient = fixture.Client(fixture.Token(manager, owner.TenantId, owner.ShopId));
        Assert.Equal(HttpStatusCode.OK, (await managerClient.GetAsync("/api/v1/customers/export?format=csv")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await managerClient.PutAsJsonAsync($"/api/v1/customers/{id}/credit", new { creditAllowed = true, creditLimit = 500, paymentDueDays = 7 })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await managerClient.PutAsJsonAsync($"/api/v1/customers/{id}/activation", new { isActive = false })).StatusCode);

        var permissions = await GetArrayAsync(salesClient, "/api/v1/auth/permissions");
        Assert.DoesNotContain(permissions, p => p!.GetValue<string>() is "customers.import" or "customers.export" or "customers.credit.manage");
    }

    [Fact]
    public async Task ImportValidatesPreviewsAndCommitsAllOrNothing()
    {
        var owner = await fixture.OnboardAsync("cust-import");
        using var client = fixture.Client(owner.Token);
        await ReadAsync(await client.PostAsJsonAsync("/api/v1/customers", Customer("Existing", "9866666666")), HttpStatusCode.Created);

        var template = await client.GetAsync("/api/v1/customers/import/template?format=csv");
        Assert.Equal(HttpStatusCode.OK, template.StatusCode);
        Assert.StartsWith("CustomerName,MobileNumber,", (await template.Content.ReadAsStringAsync()).TrimStart('﻿'), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/customers/import/template?format=xlsx")).StatusCode);

        const string header = "CustomerName,MobileNumber,WhatsAppNumber,CustomerType,Gstin,BillingAddressLine1,City,State,PinCode,DeliveryAddressLine1,IsActive";
        var bad = $"{header}\nGood One,9877700001,,Retail Customer,,1 Road,Pune,MH,411001,Warehouse 4,yes\nBad Phone,123,,retail_customer,,1 Road,Pune,MH,411001,,\nBad Type,9877700003,,Alien,,1 Road,Pune,MH,411001,,\nBad Gstin,9877700004,,Distributor,27AAPFU0939F1ZA,1 Road,Pune,MH,411001,,maybe";
        var preview = await ReadAsync(await client.PostAsync("/api/v1/customers/import", Csv(bad)), HttpStatusCode.OK);
        Assert.False(preview["committed"]!.GetValue<bool>());
        Assert.Equal(4, preview["totalRows"]!.GetValue<int>());
        Assert.Equal(1, preview["validRows"]!.GetValue<int>());
        var errorCells = preview["errors"]!.AsArray().Select(e => $"{e!["row"]}:{e["column"]}").ToArray();
        Assert.Contains("3:MobileNumber", errorCells);
        Assert.Contains("4:CustomerType", errorCells);
        Assert.Contains("5:IsActive", errorCells);

        var rejected = await ReadAsync(await client.PostAsync("/api/v1/customers/import?commit=true", Csv(bad)), HttpStatusCode.OK);
        Assert.False(rejected["committed"]!.GetValue<bool>());
        Assert.Equal(1, (await GetAsync(client, "/api/v1/customers"))["totalCount"]!.GetValue<int>()); // nothing imported

        // Row 3 duplicates the existing customer (WhatsApp = existing mobile); row 4 repeats row 2's mobile.
        var good = $"{header}\nAnil,9877700001,,Retail Customer,,1 Road,Pune,MH,411001,Warehouse 4,yes\nSunita,9877700002,9866666666,Wholesale Customer,{Gstin("ABCDE1234F")},2 Road,Pune,MH,411002,,true\nAnil Again,+91 98777 00001,,Regular Customer,,3 Road,Pune,MH,411003,,false\nMeera,9877700005,,Business Customer,,5 Road,Mumbai,MH,400001,,0";
        var skipped = await ReadAsync(await client.PostAsync("/api/v1/customers/import?commit=true", Csv(good)), HttpStatusCode.OK);
        Assert.True(skipped["committed"]!.GetValue<bool>());
        Assert.Equal(2, skipped["importedCount"]!.GetValue<int>());
        Assert.Equal(2, skipped["skippedDuplicateCount"]!.GetValue<int>());
        var dupes = skipped["duplicates"]!.AsArray();
        Assert.Contains(dupes, d => d!["row"]!.GetValue<int>() == 3 && d["existingCustomers"]!.AsArray().Count == 1);
        Assert.Contains(dupes, d => d!["row"]!.GetValue<int>() == 4 && d["duplicateOfRow"]!.GetValue<int>() == 2);

        var anil = Single(await GetAsync(client, "/api/v1/customers?search=Anil"));
        var anilDetail = await GetAsync(client, $"/api/v1/customers/{anil["customerId"]}");
        Assert.Equal("Warehouse 4", Assert.Single(anilDetail["deliveryAddresses"]!.AsArray())!["addressLine1"]!.GetValue<string>());
        Assert.False(Single(await GetAsync(client, "/api/v1/customers?search=Meera"))["isActive"]!.GetValue<bool>());

        // Excel import, with the user choosing to import a reviewed duplicate.
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Customers");
        string[] cols = ["CustomerName", "MobileNumber", "CustomerType", "BillingAddressLine1", "City", "State", "PinCode"];
        string[] values = ["Excel Person", "9866666666", "Distributor", "9 Lane", "Nashik", "MH", "422001"];
        for (var i = 0; i < cols.Length; i++)
        {
            sheet.Cell(1, i + 1).SetValue(cols[i]);
            sheet.Cell(2, i + 1).SetValue(values[i]);
        }

        using var xlsx = new MemoryStream();
        workbook.SaveAs(xlsx);
        var excelImport = await ReadAsync(await client.PostAsync("/api/v1/customers/import?commit=true&duplicateHandling=import", ApiTestFiles.File(xlsx.ToArray(), "customers.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")), HttpStatusCode.OK);
        Assert.Equal(1, excelImport["importedCount"]!.GetValue<int>());
        Assert.Single(excelImport["duplicates"]!.AsArray());

        var missingColumns = await ReadAsync(await client.PostAsync("/api/v1/customers/import", Csv("CustomerName,City\nX,Pune")), HttpStatusCode.OK);
        Assert.Contains("Missing required columns", missingColumns["errors"]![0]!["message"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/v1/customers/import", ApiTestFiles.File("x"u8.ToArray(), "customers.txt", "text/plain"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/v1/customers/import", ApiTestFiles.File([0x4D, 0x5A, 0x90, 0x00], "customers.xlsx", "application/octet-stream"))).StatusCode);
    }

    [Fact]
    public async Task ExportUsesFiltersAndNeutralizesFormulas()
    {
        var owner = await fixture.OnboardAsync("cust-export");
        using var client = fixture.Client(owner.Token);
        await ReadAsync(await client.PostAsJsonAsync("/api/v1/customers", Customer("=HYPERLINK(\"http://evil\")", "9888800001")), HttpStatusCode.Created);
        await ReadAsync(await client.PostAsJsonAsync("/api/v1/customers", Customer("Plain Name", "9888800002", type: Wholesale)), HttpStatusCode.Created);

        var csv = (await (await client.GetAsync("/api/v1/customers/export?format=csv")).Content.ReadAsStringAsync()).TrimStart('﻿');
        var lines = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.StartsWith("CustomerCode,CustomerName,MobileNumber", lines[0], StringComparison.Ordinal);
        Assert.Equal(3, lines.Length);
        Assert.Contains("\"'=HYPERLINK(\"\"http://evil\"\")\"", csv, StringComparison.Ordinal);
        Assert.Contains(",+919888800002,", csv, StringComparison.Ordinal); // phone numbers are not mangled

        var filtered = await (await client.GetAsync($"/api/v1/customers/export?format=csv&customerTypeId={Wholesale}")).Content.ReadAsStringAsync();
        Assert.Equal(2, filtered.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);

        var xlsx = await client.GetAsync("/api/v1/customers/export?format=xlsx");
        using var workbook = new XLWorkbook(await xlsx.Content.ReadAsStreamAsync());
        var sheet = workbook.Worksheets.First();
        Assert.False(sheet.Cell(2, 2).HasFormula);
        Assert.Equal("=HYPERLINK(\"http://evil\")", sheet.Cell(2, 2).GetString());
    }

    [Fact]
    public async Task TenantsCannotSeeOrChangeEachOthersCustomers()
    {
        var a = await fixture.OnboardAsync("tenant-a");
        var b = await fixture.OnboardAsync("tenant-b");
        using var clientA = fixture.Client(a.Token);
        using var clientB = fixture.Client(b.Token);
        var customerA = await ReadAsync(await clientA.PostAsJsonAsync("/api/v1/customers", Customer("Only In A", "9899900001", gstin: Gstin("AAPFU0939F"))), HttpStatusCode.Created);
        var idA = customerA["customerId"]!.GetValue<Guid>();
        var addressA = await ReadAsync(await clientA.PostAsJsonAsync($"/api/v1/customers/{idA}/addresses", Address("A", "411001")), HttpStatusCode.Created);

        Assert.Equal(HttpStatusCode.NotFound, (await clientB.GetAsync($"/api/v1/customers/{idA}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.PutAsJsonAsync($"/api/v1/customers/{idA}", Customer("Hijack", "9899900002"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.PutAsJsonAsync($"/api/v1/customers/{idA}/activation", new { isActive = false })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.GetAsync($"/api/v1/customers/{idA}/addresses")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.DeleteAsync($"/api/v1/customers/{idA}/addresses/{addressA["customerAddressId"]}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.PutAsJsonAsync($"/api/v1/customers/{idA}/credit", new { creditAllowed = true, creditLimit = 1, paymentDueDays = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.PostAsync($"/api/v1/customers/{idA}/link-current-shop", null)).StatusCode);
        Assert.Equal(0, (await GetAsync(clientB, "/api/v1/customers?scope=all&search=Only"))["totalCount"]!.GetValue<int>());

        // Same mobile and GSTIN in another business: not a duplicate there, and codes restart per tenant.
        Assert.Empty(await GetArrayAsync2(clientB, "/api/v1/customers/duplicates/check", new { mobileNumber = "9899900001", gstin = Gstin("AAPFU0939F") }));
        var customerB = await ReadAsync(await clientB.PostAsJsonAsync("/api/v1/customers", Customer("Same Phone In B", "9899900001", gstin: Gstin("AAPFU0939F"))), HttpStatusCode.Created);
        Assert.Equal("CUS-000001", customerB["customerCode"]!.GetValue<string>());
        var csvB = await (await clientB.GetAsync("/api/v1/customers/export?format=csv&scope=all")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("Only In A", csvB, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DatabaseEnforcesTenantIsolationForCustomers()
    {
        var a = await fixture.OnboardAsync("db-a");
        var b = await fixture.OnboardAsync("db-b");
        using var clientA = fixture.Client(a.Token);
        var idA = (await ReadAsync(await clientA.PostAsJsonAsync("/api/v1/customers", Customer("Db Only A", "9811100001")), HttpStatusCode.Created))["customerId"]!.GetValue<Guid>();

        // RLS: the application role, scoped to tenant B, cannot read tenant A's rows.
        await using (var app = new NpgsqlConnection(ApiTestFixture.AppConnectionString))
        {
            await app.OpenAsync();
            await using var tx = await app.BeginTransactionAsync();
            await new NpgsqlCommand($"SELECT set_config('app.current_tenant_id','{b.TenantId}',true)", app, tx).ExecuteNonQueryAsync();
            Assert.Equal(0L, await new NpgsqlCommand($"SELECT count(*) FROM customers WHERE customer_id='{idA}'", app, tx).ExecuteScalarAsync());
            Assert.Equal(5L, await new NpgsqlCommand("SELECT count(*) FROM customer_types", app, tx).ExecuteScalarAsync());
        }

        // Composite foreign keys: even a privileged connection cannot attach tenant B rows to tenant A's customer.
        var addressInsert = $"INSERT INTO customer_addresses(customer_address_id,tenant_id,customer_id,address_line1,city,state,country,pin_code,is_default,created_at,updated_at) VALUES(gen_random_uuid(),'{b.TenantId}','{idA}','x','x','x','India','411001',false,now(),now())";
        var fk = await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(addressInsert));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, fk.SqlState);
        var mappingInsert = $"INSERT INTO customer_shop_mappings(customer_shop_mapping_id,tenant_id,customer_id,shop_id,created_at) VALUES(gen_random_uuid(),'{a.TenantId}','{idA}','{b.ShopId}',now())";
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, (await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(mappingInsert))).SqlState);
        var negativeCredit = $"INSERT INTO customer_credit_settings(customer_credit_setting_id,tenant_id,customer_id,credit_allowed,credit_limit,payment_due_days,created_at,updated_at) VALUES(gen_random_uuid(),'{a.TenantId}','{idA}',true,-5,0,now(),now())";
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(negativeCredit))).SqlState);
    }

    private static async Task<string[]> Reasons(HttpClient client, object probe, Guid expectedCustomer)
    {
        var matches = await GetArrayAsync2(client, "/api/v1/customers/duplicates/check", probe);
        var match = matches.SingleOrDefault(m => m!["customerId"]!.GetValue<Guid>() == expectedCustomer);
        return match is null ? [] : match["reasons"]!.AsArray().Select(r => r!.GetValue<string>()).ToArray();
    }

    private static async Task<JsonArray> GetArrayAsync2(HttpClient client, string url, object body) =>
        (await ReadAsync(await client.PostAsJsonAsync(url, body), HttpStatusCode.OK)).AsArray();

    private static JsonNode Single(JsonNode page)
    {
        Assert.Equal(1, page["totalCount"]!.GetValue<int>());
        return page["items"]![0]!;
    }

    private static string Gstin(string pan) => "27" + pan + "1Z" + TaxIdentifierValidator.ComputeGstinCheckCharacter(("27" + pan + "1Z").AsSpan());

    private static MultipartFormDataContent Csv(string content) => ApiTestFiles.File(Encoding.UTF8.GetBytes(content), "customers.csv", "text/csv");

    private static object Customer(
        string name,
        string mobile,
        Guid? type = null,
        string? whatsApp = null,
        string? gstin = null,
        string? pan = null,
        string pinCode = "411001",
        string? email = null,
        bool delivery = false,
        bool confirm = false) => new
    {
        customerName = name,
        mobileNumber = mobile,
        whatsAppNumber = whatsApp,
        email,
        customerTypeId = type ?? Retail,
        gstin,
        panNumber = pan,
        billingAddressLine1 = "12 Market Road",
        city = "Pune",
        state = "Maharashtra",
        country = "India",
        pinCode,
        confirmDuplicate = confirm,
        deliveryAddress = delivery ? Address("Godown", "411002") : null,
    };

    private static object Address(string label, string pinCode, bool isDefault = false) => new
    {
        label,
        contactName = "Store keeper",
        contactPhone = "9800000000",
        addressLine1 = $"{label} street",
        city = "Pune",
        state = "Maharashtra",
        country = "India",
        pinCode,
        isDefault,
    };
}
