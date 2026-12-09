#pragma warning disable CA1861 // inline request payloads in tests
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Npgsql;
using static Vyapar.Infrastructure.IntegrationTests.ApiJson;

namespace Vyapar.Infrastructure.IntegrationTests;

/// <summary>Units, variants, packaging, SKUs and product selection through the real API with RLS enforced.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class ProductSkuCatalogueApiTests(ApiTestFixture fixture)
{
    private static readonly Guid Kg = Unit(3001);
    private static readonly Guid Gram = Unit(3002);
    private static readonly Guid Quintal = Unit(3003);
    private static readonly Guid Litre = Unit(3005);
    private static readonly Guid Ml = Unit(3006);
    private static readonly Guid Pcs = Unit(3007);
    private static readonly Guid Packet = Unit(3008);
    private static readonly Guid Box = Unit(3009);
    private static readonly Guid Bag = Unit(3010);
    private static readonly Guid Bottle = Unit(3011);
    private static readonly Guid Dozen = Unit(3012);

    [Fact]
    public async Task UnitsConvertOnlyWithinTheirCategory()
    {
        var owner = await fixture.OnboardAsync("units");
        using var client = fixture.Client(owner.Token);

        var units = await GetArrayAsync(client, "/api/v1/units");
        Assert.Equal(12, units.Count);
        Assert.All(units, u => Assert.True(u!["isSystemUnit"]!.GetValue<bool>()));
        Assert.Equal(["kg", "g", "q", "ton"], (await GetArrayAsync(client, "/api/v1/units?category=weight")).Select(u => u!["unitCode"]!.GetValue<string>()));
        Assert.Equal(5, (await GetArrayAsync(client, "/api/v1/unit-conversions")).Count);

        // Chained (q → kg → g) and inverted conversions come from data, not code.
        Assert.Equal(250000m, await Convert(client, 2.5m, Quintal, Gram));
        Assert.Equal(1.5m, await Convert(client, 1500m, Ml, Litre));
        Assert.Equal(24m, await Convert(client, 2m, Dozen, Pcs));
        Assert.Equal(0.25m, await Convert(client, 250m, Gram, Kg));
        var cross = await ReadAsync(await client.GetAsync($"/api/v1/unit-conversions/convert?quantity=1&fromUnitId={Kg}&toUnitId={Litre}"), HttpStatusCode.BadRequest);
        Assert.Contains("cannot be converted", cross["errors"]!["toUnitId"]![0]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal("no_conversion", (await ReadAsync(await client.GetAsync($"/api/v1/unit-conversions/convert?quantity=1&fromUnitId={Packet}&toUnitId={Pcs}"), HttpStatusCode.Conflict))["code"]!.GetValue<string>());

        // A business unit with its own conversion joins the chain: 1 crate = 24 pcs = 2 dozen.
        var crate = await ReadAsync(await client.PostAsJsonAsync("/api/v1/units", new { unitCode = "Crate", unitName = "Crate", symbol = "crt", unitCategory = "count" }), HttpStatusCode.Created);
        Assert.Equal("crate", crate["unitCode"]!.GetValue<string>());
        var crateId = crate["measurementUnitId"]!.GetValue<Guid>();
        var conversion = await ReadAsync(await client.PostAsJsonAsync("/api/v1/unit-conversions", new { fromUnitId = crateId, toUnitId = Pcs, factor = 24 }), HttpStatusCode.Created);
        Assert.Equal("1 crt = 24 pcs", conversion["description"]!.GetValue<string>());
        Assert.Equal(4m, await Convert(client, 2m, crateId, Dozen));

        Assert.NotNull((await ReadAsync(await client.PostAsJsonAsync("/api/v1/unit-conversions", new { fromUnitId = crateId, toUnitId = Kg, factor = 10 }), HttpStatusCode.BadRequest))["errors"]!["ToUnitId"]);
        Assert.Equal("conversion_exists", (await ReadAsync(await client.PostAsJsonAsync("/api/v1/unit-conversions", new { fromUnitId = Dozen, toUnitId = crateId, factor = 0.5 }), HttpStatusCode.Conflict))["code"]!.GetValue<string>());
        Assert.Equal("system_units", (await ReadAsync(await client.PostAsJsonAsync("/api/v1/unit-conversions", new { fromUnitId = Packet, toUnitId = Pcs, factor = 10 }), HttpStatusCode.Conflict))["code"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/unit-conversions", new { fromUnitId = crateId, toUnitId = Packet, factor = 0 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/units", new { unitCode = "kg", unitName = "Kilo", symbol = "kg", unitCategory = "weight" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/units", new { unitCode = "inch", unitName = "Inch", symbol = "in", unitCategory = "time" })).StatusCode);
        Assert.Equal("system_unit", (await ReadAsync(await client.PutAsJsonAsync($"/api/v1/units/{Kg}", new { unitName = "Kilo", symbol = "kg", allowsDecimal = true }), HttpStatusCode.Conflict))["code"]!.GetValue<string>());

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/v1/unit-conversions/{conversion["unitConversionId"]}")).StatusCode);
        Assert.Equal("system_conversion", (await ReadAsync(await client.DeleteAsync($"/api/v1/unit-conversions/{Guid.Parse("00000000-0000-0000-0000-000000003101")}"), HttpStatusCode.Conflict))["code"]!.GetValue<string>());

        // Another business sees the system units only.
        var other = await fixture.OnboardAsync("units-other");
        using var otherClient = fixture.Client(other.Token);
        Assert.Equal(12, (await GetArrayAsync(otherClient, "/api/v1/units")).Count);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync($"/api/v1/units/{crateId}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await otherClient.GetAsync($"/api/v1/unit-conversions/convert?quantity=1&fromUnitId={crateId}&toUnitId={Pcs}")).StatusCode);
    }

    [Fact]
    public async Task VariantsUseTheProductsOpenAttributes()
    {
        var owner = await fixture.OnboardAsync("variants");
        using var client = fixture.Client(owner.Token);
        var rice = await SetupRiceAsync(client);
        var url = $"/api/v1/products/{rice.ProductId}/variants";

        var open = await GetArrayAsync(client, $"/api/v1/products/{rice.ProductId}/variant-attributes");
        Assert.Equal(["Variety", "Origin"], open.Select(a => a!["attributeName"]!.GetValue<string>())); // Grade has a product-level value
        Assert.Equal(3, open[0]!["values"]!.AsArray().Count);

        var basmati = await ReadAsync(await client.PostAsJsonAsync(url, new
        {
            variantName = "Basmati",
            attributes = new object[] { new { productAttributeId = rice.Variety, productAttributeValueId = rice.Values["Basmati"] }, new { productAttributeId = rice.Origin, textValue = "Punjab" } },
        }), HttpStatusCode.Created);
        Assert.Equal("BASMATI", basmati["variantCode"]!.GetValue<string>());
        Assert.Equal(["Variety=Basmati", "Origin=Punjab"], basmati["attributes"]!.AsArray().Select(a => $"{a!["attributeName"]}={a["value"]}"));
        await CreateVariant(client, rice, "Kolam", "Kolam");
        await CreateVariant(client, rice, "Indrayani", "Indrayani", code: "ind");
        Assert.Equal(["BASMATI", "IND", "KOLAM"], (await GetArrayAsync(client, url)).Select(v => v!["variantCode"]!.GetValue<string>()).Order(StringComparer.Ordinal));

        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync(url, new { variantName = "Premium", attributes = new[] { new { productAttributeId = rice.Grade, productAttributeValueId = (Guid?)rice.Values["Premium"] } } }), "Attributes[0].ProductAttributeId"));
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync(url, new { variantName = "No value", attributes = new[] { new { productAttributeId = rice.Variety } } }), "Attributes[0].ProductAttributeValueId"));
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync(url, new { variantName = "Basmati 2", attributes = new object[] { new { productAttributeId = rice.Variety, productAttributeValueId = rice.Values["Basmati"] }, new { productAttributeId = rice.Origin, textValue = " punjab " } } }), "Attributes"));
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync(url, new { variantName = "BASMATI" }), "VariantName"));

        // Attributes that variants use stay assigned and open on the product.
        var assignments = $"/api/v1/products/{rice.ProductId}/attributes";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(assignments, new { attributes = new[] { new { productAttributeId = rice.Grade, productAttributeValueId = (Guid?)rice.Values["Premium"] } } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(assignments, new { attributes = new object[] { new { productAttributeId = rice.Variety, productAttributeValueId = rice.Values["Kolam"] }, new { productAttributeId = rice.Origin } } })).StatusCode);

        var updated = await ReadAsync(await client.PutAsJsonAsync($"/api/v1/product-variants/{basmati["productVariantId"]}", new
        {
            variantName = "Basmati Classic",
            variantCode = "bas",
            attributes = new[] { new { productAttributeId = rice.Variety, productAttributeValueId = rice.Values["Basmati"] } },
        }), HttpStatusCode.OK);
        Assert.Equal("BAS", updated["variantCode"]!.GetValue<string>());
        Assert.Single(updated["attributes"]!.AsArray());

        // A product may also have no variants at all.
        var sugar = await CreateProduct(client, "Sugar", rice.CategoryId, Kg);
        Assert.Empty(await GetArrayAsync(client, $"/api/v1/products/{sugar}/variants"));
    }

    [Fact]
    public async Task PackagingDefinesLooseAndFixedSalesInTheBaseUnit()
    {
        var owner = await fixture.OnboardAsync("packaging");
        using var client = fixture.Client(owner.Token);
        var rice = await SetupRiceAsync(client);
        var url = $"/api/v1/products/{rice.ProductId}/packaging";

        var noBase = await CreateProduct(client, "Mystery", rice.CategoryId, null);
        Assert.Equal("base_unit_required", (await ReadAsync(await client.PostAsJsonAsync($"/api/v1/products/{noBase}/packaging", Loose(Kg)), HttpStatusCode.Conflict))["code"]!.GetValue<string>());

        var loose = await ReadAsync(await client.PostAsJsonAsync(url, Loose(Kg, step: 0.25m)), HttpStatusCode.Created);
        Assert.Equal("Loose (kg)", loose["packagingName"]!.GetValue<string>());
        Assert.True(loose["allowsDecimalQuantity"]!.GetValue<bool>());
        Assert.Equal(1m, loose["baseQuantity"]!.GetValue<decimal>());
        var packet = await ReadAsync(await client.PostAsJsonAsync(url, Fixed(Packet, 500, Gram)), HttpStatusCode.Created);
        Assert.Equal("500 g packet", packet["packagingName"]!.GetValue<string>());
        Assert.Equal(0.5m, packet["baseQuantity"]!.GetValue<decimal>());
        Assert.Equal("1 pkt = 500 g (0.5 kg)", packet["description"]!.GetValue<string>());
        var bag = await ReadAsync(await client.PostAsJsonAsync(url, Fixed(Bag, 25, Kg)), HttpStatusCode.Created);
        Assert.Equal("1 bag = 25 kg", bag["description"]!.GetValue<string>());
        var quintalSack = await ReadAsync(await client.PostAsJsonAsync(url, Fixed(Bag, 1, Quintal, name: "Quintal sack")), HttpStatusCode.Created);
        Assert.Equal(100m, quintalSack["baseQuantity"]!.GetValue<decimal>());

        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync(url, Fixed(Bottle, 1, Litre)), "PackUnitId")); // litres are not kilograms
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync(url, Loose(Pcs)), "SellingUnitId"));
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync(url, Loose(Gram, step: 0.5m)), "QuantityStep")); // grams are whole numbers
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync(url, new { packagingType = "fixed", sellingUnitId = Bag }), "PackQuantity"));
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync(url, Fixed(Bag, 25, Kg)), "PackagingName"));

        // Packs of packs: a box of 12 one-litre bottles holds 12 L.
        var oil = await CreateProduct(client, "Sunflower Oil", rice.CategoryId, Litre);
        var oilUrl = $"/api/v1/products/{oil}/packaging";
        var bottle = await ReadAsync(await client.PostAsJsonAsync(oilUrl, Fixed(Bottle, 1, Litre)), HttpStatusCode.Created);
        var small = await ReadAsync(await client.PostAsJsonAsync(oilUrl, Fixed(Bottle, 200, Ml)), HttpStatusCode.Created);
        Assert.Equal(0.2m, small["baseQuantity"]!.GetValue<decimal>());
        var box = await ReadAsync(await client.PostAsJsonAsync(oilUrl, new { packagingType = "fixed", sellingUnitId = Box, packQuantity = 12, innerPackagingOptionId = Pid(bottle) }), HttpStatusCode.Created);
        Assert.Equal(12m, box["baseQuantity"]!.GetValue<decimal>());
        Assert.Equal("Box of 12 × 1 L bottle", box["packagingName"]!.GetValue<string>());
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync(oilUrl, new { packagingType = "fixed", sellingUnitId = Box, packQuantity = 2.5, innerPackagingOptionId = Pid(bottle) }), "PackQuantity"));
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync(url, new { packagingType = "fixed", sellingUnitId = Box, packQuantity = 2, innerPackagingOptionId = Pid(bottle) }), "InnerPackagingOptionId")); // other product

        // Unused options can change and be deleted; the base unit is locked once packaging exists.
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/v1/product-packaging/{Pid(quintalSack)}", Fixed(Bag, 50, Kg, name: "Half-quintal sack"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/v1/product-packaging/{Pid(quintalSack)}")).StatusCode);
        Assert.Equal("base_unit_in_use", (await ReadAsync(await client.PutAsJsonAsync($"/api/v1/products/{rice.ProductId}", new { productName = "Rice", productCode = "RICE", productCategoryId = rice.CategoryId, baseUnitId = Gram }), HttpStatusCode.Conflict))["code"]!.GetValue<string>());
        Assert.Equal(3, (await GetArrayAsync(client, url)).Count); // loose, packet, bag
    }

    [Fact]
    public async Task SkusAreUniqueGeneratedAndNeverOverwritten()
    {
        var owner = await fixture.OnboardAsync("skus");
        using var client = fixture.Client(owner.Token);
        var rice = await SetupRiceAsync(client);
        var basmati = await CreateVariant(client, rice, "Basmati", "Basmati");
        var kolam = await CreateVariant(client, rice, "Kolam", "Kolam", code: "KOL");
        var pack = $"/api/v1/products/{rice.ProductId}/packaging";
        var oneKg = Pid(await ReadAsync(await client.PostAsJsonAsync(pack, Fixed(Packet, 1, Kg)), HttpStatusCode.Created));
        var fiveKg = Pid(await ReadAsync(await client.PostAsJsonAsync(pack, Fixed(Bag, 5, Kg)), HttpStatusCode.Created));
        var twentyFive = Pid(await ReadAsync(await client.PostAsJsonAsync(pack, Fixed(Bag, 25, Kg)), HttpStatusCode.Created));
        var basmatiOnly = Pid(await ReadAsync(await client.PostAsJsonAsync(pack, new { packagingType = "fixed", sellingUnitId = Packet, packQuantity = 2, packUnitId = Kg, productVariantId = basmati }), HttpStatusCode.Created));
        var url = $"/api/v1/products/{rice.ProductId}/skus";

        // Never guess: a product with variants needs the variant on every SKU.
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync(url, new { productPackagingOptionId = oneKg }), "ProductVariantId"));
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync(url, new { productVariantId = kolam, productPackagingOptionId = basmatiOnly }), "ProductPackagingOptionId"));

        var generated = await ReadAsync(await client.PostAsJsonAsync($"{url}/generate-code", new { productVariantId = basmati, productPackagingOptionId = oneKg }), HttpStatusCode.OK);
        Assert.Equal("RICE-BASMATI-1KG", generated["skuCode"]!.GetValue<string>());
        var first = await ReadAsync(await client.PostAsJsonAsync(url, new { productVariantId = basmati, productPackagingOptionId = oneKg, barcode = "8901000000011" }), HttpStatusCode.Created);
        Assert.Equal("RICE-BASMATI-1KG", first["skuCode"]!.GetValue<string>());
        Assert.Equal(1m, first["conversionFactorToBase"]!.GetValue<decimal>());
        Assert.Equal("Rice · Basmati · 1 kg packet", first["displayName"]!.GetValue<string>());
        var manual = await ReadAsync(await client.PostAsJsonAsync(url, new { productVariantId = kolam, productPackagingOptionId = twentyFive, skuCode = "rice-kol-25kg", minOrderQuantity = 2, maxOrderQuantity = 10 }), HttpStatusCode.Created);
        Assert.Equal("RICE-KOL-25KG", manual["skuCode"]!.GetValue<string>());
        Assert.Equal(25m, manual["conversionFactorToBase"]!.GetValue<decimal>());

        // Duplicates are reported, never overwritten.
        var dupCode = await ErrorsOf(client.PostAsJsonAsync(url, new { productVariantId = kolam, productPackagingOptionId = fiveKg, skuCode = "RICE-BASMATI-1KG" }), "SkuCode");
        Assert.Contains("never overwritten", dupCode![0]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync(url, new { productVariantId = basmati, productPackagingOptionId = oneKg, skuCode = "OTHER" }), "ProductPackagingOptionId"));
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync(url, new { productVariantId = kolam, productPackagingOptionId = oneKg, barcode = "8901000000011" }), "Barcode"));
        Assert.Equal("RICE-BASMATI-1KG", (await GetAsync(client, $"/api/v1/product-skus/{first["productSkuId"]}"))["skuCode"]!.GetValue<string>());
        // Generated codes use the variant code (KOL) and pack contents.
        Assert.Equal("RICE-KOL-1KG", (await ReadAsync(await client.PostAsJsonAsync($"{url}/generate-code", new { productVariantId = kolam, productPackagingOptionId = oneKg }), HttpStatusCode.OK))["skuCode"]!.GetValue<string>());

        // Bulk: all or nothing.
        var badBulk = await ReadAsync(await client.PostAsJsonAsync($"{url}/bulk", new
        {
            items = new object[] { new { productVariantId = kolam, productPackagingOptionId = oneKg }, new { productVariantId = kolam, productPackagingOptionId = oneKg } },
        }), HttpStatusCode.BadRequest);
        Assert.NotNull(badBulk["errors"]!["Items[1].ProductPackagingOptionId"]);
        Assert.Equal(2, (await GetArrayAsync(client, url)).Count);
        var bulk = await ReadAsync(await client.PostAsJsonAsync($"{url}/bulk", new
        {
            items = new object[] { new { productVariantId = kolam, productPackagingOptionId = oneKg }, new { productVariantId = kolam, productPackagingOptionId = fiveKg }, new { productVariantId = basmati, productPackagingOptionId = fiveKg } },
        }), HttpStatusCode.Created);
        Assert.Equal(["RICE-KOL-1KG", "RICE-KOL-5KG", "RICE-BASMATI-5KG"], bulk.AsArray().Select(s => s!["skuCode"]!.GetValue<string>()));
        Assert.Equal(5, (await GetArrayAsync(client, url)).Count);

        // Lookup and search by code or barcode.
        Assert.Equal(Id(first), (await GetAsync(client, "/api/v1/product-skus/lookup?code=8901000000011"))["productSkuId"]!.GetValue<Guid>());
        Assert.Equal(Id(first), (await GetAsync(client, "/api/v1/product-skus/lookup?code=rice-basmati-1kg"))["productSkuId"]!.GetValue<Guid>());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/product-skus/lookup?code=NOPE")).StatusCode);
        Assert.Equal(3, (await GetAsync(client, "/api/v1/product-skus?search=KOL-"))["totalCount"]!.GetValue<int>()); // RICE-KOL-25KG, -1KG, -5KG
        Assert.Equal(1, (await GetAsync(client, "/api/v1/product-skus?search=8901000000011"))["totalCount"]!.GetValue<int>());

        // Search by name too: every word must match the code, product, variant or packaging name.
        Assert.Equal(3, (await GetAsync(client, "/api/v1/product-skus?search=kolam"))["totalCount"]!.GetValue<int>());
        Assert.Equal(2, (await GetAsync(client, "/api/v1/product-skus?search=rice%20kolam%20bag"))["totalCount"]!.GetValue<int>());
        Assert.Equal("RICE-BASMATI-1KG", (await GetAsync(client, "/api/v1/product-skus?search=Basmati%20packet"))["items"]![0]!["skuCode"]!.GetValue<string>());
        Assert.Equal(0, (await GetAsync(client, "/api/v1/product-skus?search=kolam%20basmati"))["totalCount"]!.GetValue<int>());
        Assert.Equal(2, (await GetAsync(client, $"/api/v1/product-skus?productVariantId={basmati}"))["totalCount"]!.GetValue<int>());

        // Editing keeps the combination; changing the code to a taken one is refused.
        Assert.NotNull(await ErrorsOf(client.PutAsJsonAsync($"/api/v1/product-skus/{first["productSkuId"]}", new { skuCode = "RICE-KOL-25KG", minOrderQuantity = 1 }), "SkuCode"));
        Assert.Equal("RB1", (await ReadAsync(await client.PutAsJsonAsync($"/api/v1/product-skus/{first["productSkuId"]}", new { skuCode = "rb1", barcode = "8901000000011", minOrderQuantity = 1 }), HttpStatusCode.OK))["skuCode"]!.GetValue<string>());

        // Packaging used by SKUs keeps its contents; a variant's deactivation takes its SKUs with it.
        Assert.Equal("packaging_in_use", (await ReadAsync(await client.PutAsJsonAsync($"/api/v1/product-packaging/{oneKg}", Fixed(Packet, 2, Kg)), HttpStatusCode.Conflict))["code"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/v1/product-packaging/{oneKg}", Fixed(Packet, 1, Kg, name: "1 kg pouch"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"/api/v1/product-packaging/{oneKg}")).StatusCode);
        var off = await ReadAsync(await client.PutAsJsonAsync($"/api/v1/product-variants/{kolam}/activation", new { isActive = false }), HttpStatusCode.OK);
        Assert.Equal(3, off["deactivatedSkuCount"]!.GetValue<int>());
        Assert.Equal("parent_inactive", (await ReadAsync(await client.PutAsJsonAsync($"/api/v1/product-skus/{manual["productSkuId"]}/activation", new { isActive = true }), HttpStatusCode.Conflict))["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task OrderQuantitiesFollowPackagingRules()
    {
        var owner = await fixture.OnboardAsync("quantities");
        using var client = fixture.Client(owner.Token);
        var rice = await SetupRiceAsync(client);
        var basmati = await CreateVariant(client, rice, "Basmati", "Basmati");
        var pack = $"/api/v1/products/{rice.ProductId}/packaging";
        var url = $"/api/v1/products/{rice.ProductId}/skus";
        var loose = Pid(await ReadAsync(await client.PostAsJsonAsync(pack, Loose(Kg, step: 0.25m)), HttpStatusCode.Created));
        var packet = Pid(await ReadAsync(await client.PostAsJsonAsync(pack, Fixed(Packet, 500, Gram)), HttpStatusCode.Created));
        var bag = Pid(await ReadAsync(await client.PostAsJsonAsync(pack, Fixed(Bag, 25, Kg)), HttpStatusCode.Created));

        var looseSku = await ReadAsync(await client.PostAsJsonAsync(url, new { productVariantId = basmati, productPackagingOptionId = loose }), HttpStatusCode.Created);
        Assert.True(looseSku["isLoose"]!.GetValue<bool>());
        Assert.True(looseSku["allowsDecimalQuantity"]!.GetValue<bool>());
        Assert.Equal(0.25m, looseSku["minOrderQuantity"]!.GetValue<decimal>());
        var packetSku = await ReadAsync(await client.PostAsJsonAsync(url, new { productVariantId = basmati, productPackagingOptionId = packet }), HttpStatusCode.Created);
        Assert.False(packetSku["allowsDecimalQuantity"]!.GetValue<bool>());
        var bagSku = await ReadAsync(await client.PostAsJsonAsync(url, new { productVariantId = basmati, productPackagingOptionId = bag, minOrderQuantity = 2, maxOrderQuantity = 10 }), HttpStatusCode.Created);

        // Loose: decimals in steps of 0.25 kg.
        Assert.Equal((true, 2.75m), await Check(client, looseSku, 2.75m));
        Assert.False((await Check(client, looseSku, 2.3m)).Valid);
        Assert.False((await Check(client, looseSku, 0.1m)).Valid);
        // Packets: whole packs only; 3 × 500 g = 1.5 kg.
        Assert.Equal((true, 1.5m), await Check(client, packetSku, 3m));
        Assert.False((await Check(client, packetSku, 1.5m)).Valid);
        // Bags: whole packs within the SKU's limits.
        Assert.Equal((true, 100m), await Check(client, bagSku, 4m));
        Assert.False((await Check(client, bagSku, 1m)).Valid);
        Assert.False((await Check(client, bagSku, 11m)).Valid);
        Assert.False((await Check(client, bagSku, 0m)).Valid);

        // Order limits obey the same rules.
        Assert.NotNull(await ErrorsOf(client.PutAsJsonAsync($"/api/v1/product-skus/{bagSku["productSkuId"]}", new { skuCode = bagSku["skuCode"]!.GetValue<string>(), minOrderQuantity = 1.5 }), "MinOrderQuantity"));
        Assert.NotNull(await ErrorsOf(client.PutAsJsonAsync($"/api/v1/product-skus/{looseSku["productSkuId"]}", new { skuCode = looseSku["skuCode"]!.GetValue<string>(), minOrderQuantity = 1, maxOrderQuantity = 0.5 }), "MaxOrderQuantity"));
    }

    [Fact]
    public async Task SelectionNeverGuessesBetweenVariants()
    {
        var owner = await fixture.OnboardAsync("selection");
        using var client = fixture.Client(owner.Token);
        var rice = await SetupRiceAsync(client);
        var basmati = await CreateVariant(client, rice, "Basmati", "Basmati");
        var kolam = await CreateVariant(client, rice, "Kolam", "Kolam");
        var pack = $"/api/v1/products/{rice.ProductId}/packaging";
        var oneKg = Pid(await ReadAsync(await client.PostAsJsonAsync(pack, Fixed(Packet, 1, Kg)), HttpStatusCode.Created));
        var fiveKg = Pid(await ReadAsync(await client.PostAsJsonAsync(pack, Fixed(Bag, 5, Kg)), HttpStatusCode.Created));
        var url = $"/api/v1/products/{rice.ProductId}/skus";
        var basmati1 = await ReadAsync(await client.PostAsJsonAsync(url, new { productVariantId = basmati, productPackagingOptionId = oneKg, barcode = "8902000000017" }), HttpStatusCode.Created);
        var basmati5 = await ReadAsync(await client.PostAsJsonAsync(url, new { productVariantId = basmati, productPackagingOptionId = fiveKg }), HttpStatusCode.Created);
        var kolam1 = await ReadAsync(await client.PostAsJsonAsync(url, new { productVariantId = kolam, productPackagingOptionId = oneKg }), HttpStatusCode.Created);
        var sugar = await CreateProduct(client, "Sugar", rice.CategoryId, Kg);
        var sugarPack = Pid(await ReadAsync(await client.PostAsJsonAsync($"/api/v1/products/{sugar}/packaging", Fixed(Packet, 1, Kg)), HttpStatusCode.Created));
        await ReadAsync(await client.PostAsJsonAsync($"/api/v1/products/{sugar}/skus", new { productPackagingOptionId = sugarPack }), HttpStatusCode.Created);

        // "rice" could be several items: nothing is selected, the user chooses from grouped candidates.
        var ambiguous = await GetAsync(client, "/api/v1/product-skus/match?query=rice");
        Assert.Equal("ambiguous", ambiguous["status"]!.GetValue<string>());
        Assert.True(ambiguous["requiresConfirmation"]!.GetValue<bool>());
        Assert.Null(ambiguous["selectedSkuId"]);
        Assert.Equal(3, ambiguous["matchCount"]!.GetValue<int>());
        var group = Assert.Single(ambiguous["products"]!.AsArray())!;
        Assert.Equal(["Basmati", "Kolam"], group["variants"]!.AsArray().Select(v => v!["variant"]!["variantName"]!.GetValue<string>()));

        // Narrowing to one name match still needs confirmation; units may be written together ("5kg").
        var single = await GetAsync(client, "/api/v1/product-skus/match?query=basmati%205kg");
        Assert.Equal("single", single["status"]!.GetValue<string>());
        Assert.True(single["requiresConfirmation"]!.GetValue<bool>());
        Assert.Null(single["selectedSkuId"]);
        Assert.Equal(Id(basmati5), single["products"]![0]!["variants"]![0]!["skus"]![0]!["productSkuId"]!.GetValue<Guid>());
        Assert.Equal(2, (await GetAsync(client, "/api/v1/product-skus/match?query=1kg%20packet%20rice"))["matchCount"]!.GetValue<int>());

        // Only an exact code or barcode selects directly.
        var byCode = await GetAsync(client, $"/api/v1/product-skus/match?query={kolam1["skuCode"]!.GetValue<string>().ToLowerInvariant()}");
        Assert.Equal("exact", byCode["status"]!.GetValue<string>());
        Assert.False(byCode["requiresConfirmation"]!.GetValue<bool>());
        Assert.Equal(Id(kolam1), byCode["selectedSkuId"]!.GetValue<Guid>());
        Assert.Equal(Id(basmati1), (await GetAsync(client, "/api/v1/product-skus/match?query=8902000000017"))["selectedSkuId"]!.GetValue<Guid>());
        Assert.Equal("none", (await GetAsync(client, "/api/v1/product-skus/match?query=wheat"))["status"]!.GetValue<string>());
        Assert.Equal("none", (await GetAsync(client, "/api/v1/product-skus/match?query=%25"))["status"]!.GetValue<string>());

        // Inactive items are not offered.
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/product-skus/{kolam1["productSkuId"]}/activation", new { isActive = false }), HttpStatusCode.OK);
        Assert.Equal(2, (await GetAsync(client, "/api/v1/product-skus/match?query=rice"))["matchCount"]!.GetValue<int>());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/product-skus/match?query=%20")).StatusCode);
    }

    [Fact]
    public async Task PermissionsGuardVariantSkuUnitAndPackagingChanges()
    {
        var owner = await fixture.OnboardAsync("sku-perms");
        using var ownerClient = fixture.Client(owner.Token);
        var rice = await SetupRiceAsync(ownerClient);
        var basmati = await CreateVariant(ownerClient, rice, "Basmati", "Basmati");
        var packaging = Pid(await ReadAsync(await ownerClient.PostAsJsonAsync($"/api/v1/products/{rice.ProductId}/packaging", Fixed(Bag, 5, Kg)), HttpStatusCode.Created));
        var sku = await ReadAsync(await ownerClient.PostAsJsonAsync($"/api/v1/products/{rice.ProductId}/skus", new { productVariantId = basmati, productPackagingOptionId = packaging }), HttpStatusCode.Created);

        var sales = await fixture.CreateUserAsync("sales");
        var inventory = await fixture.CreateUserAsync("inventory");
        var cashier = await fixture.CreateUserAsync("cashier");
        var manager = await fixture.CreateUserAsync("manager");
        await fixture.AddMemberAsync(owner.TenantId, sales.UserId, "sales_staff");
        await fixture.AddMemberAsync(owner.TenantId, inventory.UserId, "inventory_manager");
        await fixture.AddMemberAsync(owner.TenantId, cashier.UserId, "cashier");
        await fixture.AddMemberAsync(owner.TenantId, manager.UserId, "shop_manager");

        foreach (var viewer in new[] { sales, inventory })
        {
            using var c = fixture.Client(fixture.Token(viewer, owner.TenantId, owner.ShopId));
            Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/api/v1/products/{rice.ProductId}/variants")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/api/v1/products/{rice.ProductId}/skus")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/v1/product-skus/match?query=rice")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync($"/api/v1/products/{rice.ProductId}/variants", new { variantName = "Kolam" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync($"/api/v1/products/{rice.ProductId}/packaging", Fixed(Bag, 10, Kg))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync($"/api/v1/products/{rice.ProductId}/skus/generate-code", new { productVariantId = basmati, productPackagingOptionId = packaging })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await c.PutAsJsonAsync($"/api/v1/product-skus/{sku["productSkuId"]}/activation", new { isActive = false })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync("/api/v1/units", new { unitCode = "crate", unitName = "Crate", symbol = "crt", unitCategory = "count" })).StatusCode);
        }

        using var cashierClient = fixture.Client(fixture.Token(cashier, owner.TenantId, owner.ShopId));
        Assert.Equal(HttpStatusCode.OK, (await cashierClient.GetAsync($"/api/v1/products/{rice.ProductId}/skus")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cashierClient.GetAsync("/api/v1/product-skus/match?query=rice")).StatusCode);

        using var managerClient = fixture.Client(fixture.Token(manager, owner.TenantId, owner.ShopId));
        Assert.Equal(HttpStatusCode.Created, (await managerClient.PostAsJsonAsync($"/api/v1/products/{rice.ProductId}/variants", new { variantName = "Kolam", attributes = new[] { new { productAttributeId = rice.Variety, productAttributeValueId = (Guid?)rice.Values["Kolam"] } } })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await managerClient.PostAsJsonAsync($"/api/v1/products/{rice.ProductId}/packaging", Fixed(Bag, 10, Kg))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await managerClient.PostAsJsonAsync("/api/v1/units", new { unitCode = "crate", unitName = "Crate", symbol = "crt", unitCategory = "count" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await managerClient.PutAsJsonAsync($"/api/v1/product-skus/{sku["productSkuId"]}/activation", new { isActive = false })).StatusCode);
    }

    [Fact]
    public async Task SkuCataloguesAreIsolatedBetweenBusinesses()
    {
        var a = await fixture.OnboardAsync("sku-tenant-a");
        var b = await fixture.OnboardAsync("sku-tenant-b");
        using var clientA = fixture.Client(a.Token);
        using var clientB = fixture.Client(b.Token);
        var riceA = await SetupRiceAsync(clientA);
        var variantA = await CreateVariant(clientA, riceA, "Basmati", "Basmati");
        var packA = Pid(await ReadAsync(await clientA.PostAsJsonAsync($"/api/v1/products/{riceA.ProductId}/packaging", Fixed(Bag, 5, Kg)), HttpStatusCode.Created));
        var skuA = await ReadAsync(await clientA.PostAsJsonAsync($"/api/v1/products/{riceA.ProductId}/skus", new { productVariantId = variantA, productPackagingOptionId = packA, barcode = "8903000000016" }), HttpStatusCode.Created);

        Assert.Equal(HttpStatusCode.NotFound, (await clientB.GetAsync($"/api/v1/product-variants/{variantA}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.GetAsync($"/api/v1/product-packaging/{packA}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.GetAsync($"/api/v1/product-skus/{skuA["productSkuId"]}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.GetAsync($"/api/v1/products/{riceA.ProductId}/skus")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.PostAsJsonAsync($"/api/v1/products/{riceA.ProductId}/skus", new { productPackagingOptionId = packA })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.GetAsync("/api/v1/product-skus/lookup?code=8903000000016")).StatusCode);
        Assert.Equal("none", (await GetAsync(clientB, "/api/v1/product-skus/match?query=rice"))["status"]!.GetValue<string>());

        // B's own product cannot borrow A's variant or packaging, and SKU codes and barcodes are per business.
        var riceB = await SetupRiceAsync(clientB);
        var urlB = $"/api/v1/products/{riceB.ProductId}/skus";
        Assert.NotNull(await ErrorsOf(clientB.PostAsJsonAsync(urlB, new { productPackagingOptionId = packA }), "ProductPackagingOptionId"));
        var variantB = await CreateVariant(clientB, riceB, "Basmati", "Basmati");
        var packB = Pid(await ReadAsync(await clientB.PostAsJsonAsync($"/api/v1/products/{riceB.ProductId}/packaging", Fixed(Bag, 5, Kg)), HttpStatusCode.Created));
        Assert.NotNull(await ErrorsOf(clientB.PostAsJsonAsync(urlB, new { productVariantId = variantA, productPackagingOptionId = packB }), "ProductVariantId"));
        var skuB = await ReadAsync(await clientB.PostAsJsonAsync(urlB, new { productVariantId = variantB, productPackagingOptionId = packB, barcode = "8903000000016" }), HttpStatusCode.Created);
        Assert.Equal(skuA["skuCode"]!.GetValue<string>(), skuB["skuCode"]!.GetValue<string>());
    }

    [Fact]
    public async Task DatabaseEnforcesSkuCatalogueIntegrity()
    {
        var a = await fixture.OnboardAsync("sku-db-a");
        var b = await fixture.OnboardAsync("sku-db-b");
        using var clientA = fixture.Client(a.Token);
        var rice = await SetupRiceAsync(clientA);
        var sugar = await CreateProduct(clientA, "Sugar", rice.CategoryId, Kg);
        var variant = await CreateVariant(clientA, rice, "Basmati", "Basmati");
        var riceBag = Pid(await ReadAsync(await clientA.PostAsJsonAsync($"/api/v1/products/{rice.ProductId}/packaging", Fixed(Bag, 5, Kg)), HttpStatusCode.Created));
        var sugarBag = Pid(await ReadAsync(await clientA.PostAsJsonAsync($"/api/v1/products/{sugar}/packaging", Fixed(Bag, 5, Kg)), HttpStatusCode.Created));
        var crate = (await ReadAsync(await clientA.PostAsJsonAsync("/api/v1/units", new { unitCode = "crate", unitName = "Crate", symbol = "crt", unitCategory = "count" }), HttpStatusCode.Created))["measurementUnitId"]!.GetValue<Guid>();
        await ReadAsync(await clientA.PostAsJsonAsync($"/api/v1/products/{rice.ProductId}/skus", new { productVariantId = variant, productPackagingOptionId = riceBag, skuCode = "DB-1" }), HttpStatusCode.Created);

        await using (var app = new NpgsqlConnection(ApiTestFixture.AppConnectionString))
        {
            await app.OpenAsync();
            await using var tx = await app.BeginTransactionAsync();
            await new NpgsqlCommand($"SELECT set_config('app.current_tenant_id','{b.TenantId}',true)", app, tx).ExecuteNonQueryAsync();
            Assert.Equal(12L, await new NpgsqlCommand("SELECT count(*) FROM measurement_units", app, tx).ExecuteScalarAsync());
            Assert.Equal(0L, await new NpgsqlCommand("SELECT count(*) FROM product_skus", app, tx).ExecuteScalarAsync());
            Assert.Equal(0L, await new NpgsqlCommand($"SELECT count(*) FROM measurement_units WHERE measurement_unit_id='{crate}'", app, tx).ExecuteScalarAsync());
        }

        // An SKU cannot combine one product with another product's packaging or variant.
        var mixed = $"INSERT INTO product_skus(product_sku_id,tenant_id,product_id,product_variant_id,product_packaging_option_id,sku_code,min_order_quantity,is_active,created_at,updated_at) VALUES(gen_random_uuid(),'{a.TenantId}','{sugar}',NULL,'{riceBag}','DB-2',1,true,now(),now())";
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, (await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(mixed))).SqlState);
        var borrowedVariant = $"INSERT INTO product_skus(product_sku_id,tenant_id,product_id,product_variant_id,product_packaging_option_id,sku_code,min_order_quantity,is_active,created_at,updated_at) VALUES(gen_random_uuid(),'{a.TenantId}','{sugar}','{variant}','{sugarBag}','DB-3',1,true,now(),now())";
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, (await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(borrowedVariant))).SqlState);
        var duplicateCode = $"INSERT INTO product_skus(product_sku_id,tenant_id,product_id,product_variant_id,product_packaging_option_id,sku_code,min_order_quantity,is_active,created_at,updated_at) VALUES(gen_random_uuid(),'{a.TenantId}','{sugar}',NULL,'{sugarBag}','DB-1',1,true,now(),now())";
        Assert.Equal(PostgresErrorCodes.UniqueViolation, (await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(duplicateCode))).SqlState);
        // Conversions only link units of one category: kilograms to litres is impossible even directly.
        var crossCategory = $"INSERT INTO unit_conversions(unit_conversion_id,tenant_id,from_unit_id,to_unit_id,unit_category,factor,created_at) VALUES(gen_random_uuid(),'{a.TenantId}','{Kg}','{Litre}','weight',1,now())";
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, (await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(crossCategory))).SqlState);
        // Packaging shape: a fixed pack needs its contents.
        var shapeless = $"INSERT INTO product_packaging_options(product_packaging_option_id,tenant_id,product_id,packaging_type,packaging_name,selling_unit_id,base_quantity,display_order,is_active,created_at,updated_at) VALUES(gen_random_uuid(),'{a.TenantId}','{sugar}','fixed','x','{Bag}',1,0,true,now(),now())";
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(shapeless))).SqlState);
        var negativeMinimum = $"UPDATE product_skus SET min_order_quantity = 0 WHERE sku_code = 'DB-1' AND tenant_id = '{a.TenantId}'";
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(negativeMinimum))).SqlState);
    }

    private sealed record RiceSetup(Guid ProductId, Guid CategoryId, Guid Variety, Guid Origin, Guid Grade, Dictionary<string, Guid> Values);

    /// <summary>Rice (base kg) with Variety (open, list), Origin (open, text) and Grade = Premium (product-level).</summary>
    private static async Task<RiceSetup> SetupRiceAsync(HttpClient client)
    {
        var category = (await ReadAsync(await client.PostAsJsonAsync("/api/v1/product-categories", new { categoryName = "Grains " + Guid.NewGuid().ToString("N")[..6] }), HttpStatusCode.Created))["productCategoryId"]!.GetValue<Guid>();
        var variety = await ReadAsync(await client.PostAsJsonAsync("/api/v1/product-attributes", new { attributeName = "Variety", dataType = "list", isVariantDimension = true, displayOrder = 1, values = new[] { "Basmati", "Kolam", "Indrayani" } }), HttpStatusCode.Created);
        var origin = await ReadAsync(await client.PostAsJsonAsync("/api/v1/product-attributes", new { attributeName = "Origin", dataType = "text", displayOrder = 2 }), HttpStatusCode.Created);
        var grade = await ReadAsync(await client.PostAsJsonAsync("/api/v1/product-attributes", new { attributeName = "Grade", dataType = "list", displayOrder = 3, values = new[] { "Premium" } }), HttpStatusCode.Created);
        var values = variety["values"]!.AsArray().Concat(grade["values"]!.AsArray())
            .ToDictionary(v => v!["value"]!.GetValue<string>(), v => v!["productAttributeValueId"]!.GetValue<Guid>());
        var product = await ReadAsync(await client.PostAsJsonAsync("/api/v1/products", new
        {
            productName = "Rice",
            productCode = "RICE",
            productCategoryId = category,
            baseUnitId = Kg,
            attributes = new object[]
            {
                new { productAttributeId = Aid(variety) },
                new { productAttributeId = Aid(origin) },
                new { productAttributeId = Aid(grade), productAttributeValueId = values["Premium"] },
            },
        }), HttpStatusCode.Created);
        Assert.Equal("kg", product["baseUnit"]!["unitCode"]!.GetValue<string>());
        return new RiceSetup(product["productId"]!.GetValue<Guid>(), category, Aid(variety), Aid(origin), Aid(grade), values);
    }

    private static async Task<Guid> CreateVariant(HttpClient client, RiceSetup rice, string name, string variety, string? code = null) =>
        (await ReadAsync(await client.PostAsJsonAsync($"/api/v1/products/{rice.ProductId}/variants", new
        {
            variantName = name,
            variantCode = code,
            attributes = new[] { new { productAttributeId = rice.Variety, productAttributeValueId = (Guid?)rice.Values[variety] } },
        }), HttpStatusCode.Created))["productVariantId"]!.GetValue<Guid>();

    private static async Task<Guid> CreateProduct(HttpClient client, string name, Guid category, Guid? baseUnit) =>
        (await ReadAsync(await client.PostAsJsonAsync("/api/v1/products", new { productName = name, productCategoryId = category, baseUnitId = baseUnit }), HttpStatusCode.Created))["productId"]!.GetValue<Guid>();

    private static async Task<decimal> Convert(HttpClient client, decimal quantity, Guid from, Guid to) =>
        (await GetAsync(client, $"/api/v1/unit-conversions/convert?quantity={quantity.ToString(System.Globalization.CultureInfo.InvariantCulture)}&fromUnitId={from}&toUnitId={to}"))["convertedQuantity"]!.GetValue<decimal>();

    private static async Task<(bool Valid, decimal BaseQuantity)> Check(HttpClient client, JsonNode sku, decimal quantity)
    {
        var result = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/product-skus/{sku["productSkuId"]}/quantity-check", new { quantity }), HttpStatusCode.OK);
        return (result["isValid"]!.GetValue<bool>(), result["baseQuantity"]!.GetValue<decimal>());
    }

    private static object Loose(Guid unit, decimal? step = null) => new { packagingType = "loose", sellingUnitId = unit, quantityStep = step };

    private static object Fixed(Guid sellingUnit, decimal quantity, Guid packUnit, string? name = null) =>
        new { packagingType = "fixed", packagingName = name, sellingUnitId = sellingUnit, packQuantity = quantity, packUnitId = packUnit };

    private static async Task<JsonNode?> ErrorsOf(Task<HttpResponseMessage> request, string field) =>
        (await ReadAsync(await request, HttpStatusCode.BadRequest))["errors"]![field];

    private static Guid Unit(int id) => Guid.Parse($"00000000-0000-0000-0000-{id:000000000000}");

    private static Guid Pid(JsonNode packaging) => packaging["productPackagingOptionId"]!.GetValue<Guid>();

    private static Guid Aid(JsonNode attribute) => attribute["productAttributeId"]!.GetValue<Guid>();

    private static Guid Id(JsonNode sku) => sku["productSkuId"]!.GetValue<Guid>();
}
