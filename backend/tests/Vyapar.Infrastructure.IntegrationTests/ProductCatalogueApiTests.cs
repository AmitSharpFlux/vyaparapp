#pragma warning disable CA1861 // inline request payloads in tests
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Npgsql;
using static Vyapar.Infrastructure.IntegrationTests.ApiJson;

namespace Vyapar.Infrastructure.IntegrationTests;

/// <summary>Product catalogue through the real HTTP pipeline, with PostgreSQL RLS enforced (non-superuser app role).</summary>
[Collection(ApiTestGroup.Name)]
public sealed class ProductCatalogueApiTests(ApiTestFixture fixture)
{
    [Fact]
    public async Task CategoriesNestToAnyConfiguredDepthAndFormATree()
    {
        var owner = await fixture.OnboardAsync("cat-tree");
        using var client = fixture.Client(owner.Token);

        var rice = await CreateCategory(client, "Rice", displayOrder: 10);
        Assert.Equal("RICE", rice["categoryCode"]!.GetValue<string>());
        Assert.Equal(1, rice["level"]!.GetValue<int>());
        var basmati = await CreateCategory(client, "Basmati  Rice", Id(rice), displayOrder: 1);
        Assert.Equal("BASMATI-RICE", basmati["categoryCode"]!.GetValue<string>());
        Assert.Equal("Basmati Rice", basmati["categoryName"]!.GetValue<string>());
        Assert.Equal(["Rice", "Basmati Rice"], Strings(basmati["path"]));
        await CreateCategory(client, "Kolam Rice", Id(rice), displayOrder: 2);
        var aged = await CreateCategory(client, "1121 Aged", Id(basmati), code: "b-1121");
        Assert.Equal("B-1121", aged["categoryCode"]!.GetValue<string>());
        Assert.Equal(3, aged["level"]!.GetValue<int>());
        var wheat = await CreateCategory(client, "Wheat", displayOrder: 20);

        // Names are unique among siblings only; codes are unique in the business.
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync("/api/v1/product-categories", new { categoryName = "basmati rice", parentCategoryId = Id(rice) }), "CategoryName"));
        var organicRice = await CreateCategory(client, "Organic", Id(rice));
        var organicWheat = await CreateCategory(client, "Organic", Id(wheat));
        Assert.Equal("ORGANIC-2", organicWheat["categoryCode"]!.GetValue<string>());
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync("/api/v1/product-categories", new { categoryName = "Other", categoryCode = "RICE" }), "CategoryCode"));
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync("/api/v1/product-categories", new { categoryName = "Orphan", parentCategoryId = Guid.NewGuid() }), "ParentCategoryId"));

        // Depth is bounded (5 levels by default).
        var level4 = await CreateCategory(client, "Level 4", Id(aged));
        var level5 = await CreateCategory(client, "Level 5", Id(level4));
        Assert.Equal(5, level5["level"]!.GetValue<int>());
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync("/api/v1/product-categories", new { categoryName = "Level 6", parentCategoryId = Id(level5) }), "ParentCategoryId"));

        // Moving: no cycles, no over-deep subtrees; moving carries the subtree.
        Assert.NotNull(await ErrorsOf(client.PutAsJsonAsync($"/api/v1/product-categories/{Id(rice)}", Update("Rice", "RICE", Id(aged))), "ParentCategoryId"));
        Assert.NotNull(await ErrorsOf(client.PutAsJsonAsync($"/api/v1/product-categories/{Id(rice)}", Update("Rice", "RICE", Id(rice))), "ParentCategoryId"));
        Assert.NotNull(await ErrorsOf(client.PutAsJsonAsync($"/api/v1/product-categories/{Id(basmati)}", Update("Basmati Rice", "BASMATI-RICE", Id(organicWheat))), "ParentCategoryId"));
        Assert.NotNull(await ErrorsOf(client.PutAsJsonAsync($"/api/v1/product-categories/{Id(organicRice)}", Update("Organic", "ORGANIC", Id(wheat))), "CategoryName"));
        var moved = await ReadAsync(await client.PutAsJsonAsync($"/api/v1/product-categories/{Id(organicRice)}", Update("Organic Rice", "ORG-RICE", Id(wheat))), HttpStatusCode.OK);
        Assert.Equal(["Wheat", "Organic Rice"], Strings(moved["path"]));
        Assert.Equal(2, (await GetAsync(client, $"/api/v1/product-categories/{Id(wheat)}"))["subcategoryCount"]!.GetValue<int>());
    }

    [Fact]
    public async Task CategoryTreeCountsProductsAndCategoryUpdatesWork()
    {
        var owner = await fixture.OnboardAsync("cat-update");
        using var client = fixture.Client(owner.Token);
        var pulses = await CreateCategory(client, "Pulses");
        var toor = await CreateCategory(client, "Toor Dal", Id(pulses), displayOrder: 2);
        var moong = await CreateCategory(client, "Moong Dal", Id(pulses), displayOrder: 1);
        await CreateProduct(client, "Toor Dal Premium", Id(toor));
        await CreateProduct(client, "Toor Dal Regular", Id(toor));
        await CreateProduct(client, "Moong Dal", Id(moong));
        await CreateProduct(client, "Mixed Dal", Id(pulses));

        var tree = await GetArrayAsync(client, "/api/v1/product-categories/tree");
        var root = Assert.Single(tree)!;
        Assert.Equal(1, root["productCount"]!.GetValue<int>());
        Assert.Equal(4, root["totalProductCount"]!.GetValue<int>());
        Assert.Equal(["Moong Dal", "Toor Dal"], root["children"]!.AsArray().Select(c => c!["categoryName"]!.GetValue<string>()));
        Assert.Equal(2, root["children"]![1]!["productCount"]!.GetValue<int>());

        var updated = await ReadAsync(await client.PutAsJsonAsync($"/api/v1/product-categories/{Id(toor)}", new { categoryName = "Tur Dal", categoryCode = "tur", description = "Arhar", parentCategoryId = Id(pulses), displayOrder = 0 }), HttpStatusCode.OK);
        Assert.Equal("TUR", updated["categoryCode"]!.GetValue<string>());
        Assert.Equal(2, updated["productCount"]!.GetValue<int>());
        var promoted = await ReadAsync(await client.PutAsJsonAsync($"/api/v1/product-categories/{Id(moong)}", new { categoryName = "Moong Dal", categoryCode = "MOONG-DAL", parentCategoryId = (Guid?)null }), HttpStatusCode.OK);
        Assert.Equal(1, promoted["level"]!.GetValue<int>());

        var found = await GetArrayAsync(client, "/api/v1/product-categories?search=dal");
        Assert.Equal(["Moong Dal", "Pulses › Tur Dal"], found.Select(c => string.Join(" › ", Strings(c!["path"]))).Order(StringComparer.Ordinal));
        Assert.Single(await GetArrayAsync(client, $"/api/v1/product-categories?parentCategoryId={Id(pulses)}"));
        Assert.Equal(2, (await GetArrayAsync(client, "/api/v1/product-categories?topLevelOnly=true")).Count);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/product-categories/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task CategoriesWithDependenciesCannotBeDeleted()
    {
        var owner = await fixture.OnboardAsync("cat-delete");
        using var client = fixture.Client(owner.Token);
        var oil = await CreateCategory(client, "Oil");
        var sunflower = await CreateCategory(client, "Sunflower Oil", Id(oil));
        var product = await CreateProduct(client, "Sunflower Oil", Id(sunflower));

        var withChild = await ReadAsync(await client.DeleteAsync($"/api/v1/product-categories/{Id(oil)}"), HttpStatusCode.Conflict);
        Assert.Equal("category_in_use", withChild["code"]!.GetValue<string>());
        Assert.Equal(1, withChild["details"]!["subcategoryCount"]!.GetValue<int>());
        var withProduct = await ReadAsync(await client.DeleteAsync($"/api/v1/product-categories/{Id(sunflower)}"), HttpStatusCode.Conflict);
        Assert.Equal(1, withProduct["details"]!["productCount"]!.GetValue<int>());

        // Once the product moves away and the child is gone, deletion succeeds.
        var groundnut = await CreateCategory(client, "Groundnut Oil", Id(oil));
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/products/{product["productId"]}", new { productName = "Sunflower Oil", productCode = product["productCode"]!.GetValue<string>(), productCategoryId = Id(groundnut) }), HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/v1/product-categories/{Id(sunflower)}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/product-categories/{Id(sunflower)}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"/api/v1/product-categories/{Id(oil)}")).StatusCode);
    }

    [Fact]
    public async Task CategoryDeactivationCascadesAndBlocksNewProducts()
    {
        var owner = await fixture.OnboardAsync("cat-activation");
        using var client = fixture.Client(owner.Token);
        var rice = await CreateCategory(client, "Rice");
        var basmati = await CreateCategory(client, "Basmati Rice", Id(rice));
        var product = await CreateProduct(client, "Basmati Classic", Id(basmati));

        var off = await ReadAsync(await client.PutAsJsonAsync($"/api/v1/product-categories/{Id(rice)}/activation", new { isActive = false }), HttpStatusCode.OK);
        Assert.Equal(2, off["deactivatedCount"]!.GetValue<int>());
        Assert.False((await GetAsync(client, $"/api/v1/product-categories/{Id(basmati)}"))["isActive"]!.GetValue<bool>());
        Assert.Empty(await GetArrayAsync(client, "/api/v1/product-categories/tree"));
        Assert.Single(await GetArrayAsync(client, "/api/v1/product-categories/tree?includeInactive=true"));

        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync("/api/v1/products", Product("New Rice", Id(basmati))), "ProductCategoryId"));
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync("/api/v1/product-categories", new { categoryName = "Child", parentCategoryId = Id(rice) }), "ParentCategoryId"));
        // Existing products keep their (inactive) category and can still be edited.
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/v1/products/{product["productId"]}", new { productName = "Basmati Classic 2", productCode = product["productCode"]!.GetValue<string>(), productCategoryId = Id(basmati) })).StatusCode);

        var blocked = await ReadAsync(await client.PutAsJsonAsync($"/api/v1/product-categories/{Id(basmati)}/activation", new { isActive = true }), HttpStatusCode.Conflict);
        Assert.Equal("parent_inactive", blocked["code"]!.GetValue<string>());
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/product-categories/{Id(rice)}/activation", new { isActive = true }), HttpStatusCode.OK);
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/product-categories/{Id(basmati)}/activation", new { isActive = true }), HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/v1/products", Product("New Rice", Id(basmati)))).StatusCode);
    }

    [Fact]
    public async Task ProductsAreCreatedCodedUpdatedAndDeactivated()
    {
        var owner = await fixture.OnboardAsync("prod-crud");
        using var client = fixture.Client(owner.Token);
        var tea = await CreateCategory(client, "Tea");
        var soap = await CreateCategory(client, "Soap");

        var first = await CreateProduct(client, "Assam Tea", Id(tea), brand: "Tata", barcode: "8901234567890");
        Assert.Equal("PRD-000001", first["productCode"]!.GetValue<string>());
        Assert.Equal("Tata", first["brand"]!.GetValue<string>());
        Assert.Equal(["Tea"], Strings(first["category"]!["path"]));
        Assert.Empty(first["attributes"]!.AsArray());

        var manual = await CreateProduct(client, "Neem Soap", Id(soap), code: "prd-000002");
        Assert.Equal("PRD-000002", manual["productCode"]!.GetValue<string>());
        Assert.Equal("PRD-000003", (await CreateProduct(client, "Green Tea", Id(tea)))["productCode"]!.GetValue<string>()); // skips the manual code

        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync("/api/v1/products", Product("Dup", Id(tea), code: "PRD-000001")), "ProductCode"));
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync("/api/v1/products", Product("Dup", Id(tea), barcode: "8901234567890")), "Barcode"));
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync("/api/v1/products", Product("Bad", Id(tea), barcode: "12 34")), "Barcode"));
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync("/api/v1/products", Product("Bad", Guid.NewGuid())), "ProductCategoryId"));
        Assert.NotNull(await ErrorsOf(client.PostAsJsonAsync("/api/v1/products", Product("  ", Id(tea))), "ProductName"));

        var updated = await ReadAsync(await client.PutAsJsonAsync($"/api/v1/products/{first["productId"]}", new
        {
            productName = "Assam Tea Gold",
            productCode = "TEA-ASSAM",
            productCategoryId = Id(soap),
            brand = (string?)null,
            description = "Strong CTC tea",
            barcode = (string?)null,
        }), HttpStatusCode.OK);
        Assert.Equal("TEA-ASSAM", updated["productCode"]!.GetValue<string>());
        Assert.Equal("Soap", updated["category"]!["categoryName"]!.GetValue<string>());
        Assert.Null(updated["brand"]);
        Assert.Null(updated["barcode"]);

        var inactive = await ReadAsync(await client.PutAsJsonAsync($"/api/v1/products/{first["productId"]}/activation", new { isActive = false }), HttpStatusCode.OK);
        Assert.False(inactive["isActive"]!.GetValue<bool>());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/products/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task ProductSearchPaginatesSortsAndFiltersByCategory()
    {
        var owner = await fixture.OnboardAsync("prod-search");
        using var client = fixture.Client(owner.Token);
        var rice = await CreateCategory(client, "Rice");
        var basmati = await CreateCategory(client, "Basmati Rice", Id(rice));
        var kolam = await CreateCategory(client, "Kolam Rice", Id(rice));
        var sugar = await CreateCategory(client, "Sugar");
        for (var i = 1; i <= 12; i++)
        {
            await CreateProduct(client, $"Basmati {i:00}", Id(basmati), barcode: $"BAS{i:0000}");
        }

        for (var i = 1; i <= 8; i++)
        {
            await CreateProduct(client, $"Kolam {i:00}", Id(kolam));
        }

        await CreateProduct(client, "Plain Rice", Id(rice));
        await CreateProduct(client, "Sugar_Cubes 100%", Id(sugar));

        var page = await GetAsync(client, "/api/v1/products?pageSize=10&page=3");
        Assert.Equal(22, page["totalCount"]!.GetValue<int>());
        Assert.Equal(2, page["items"]!.AsArray().Count);
        Assert.Equal("Plain Rice", page["items"]![0]!["productName"]!.GetValue<string>());
        Assert.Equal("PRD-000022", (await GetAsync(client, "/api/v1/products?sortBy=code&sortDirection=desc&pageSize=1"))["items"]![0]!["productCode"]!.GetValue<string>());
        Assert.Equal("Sugar_Cubes 100%", (await GetAsync(client, "/api/v1/products?sortBy=createdAt&sortDirection=desc&pageSize=1"))["items"]![0]!["productName"]!.GetValue<string>());

        Assert.Equal(21, Count(await GetAsync(client, $"/api/v1/products?categoryId={Id(rice)}")));
        Assert.Equal(1, Count(await GetAsync(client, $"/api/v1/products?categoryId={Id(rice)}&includeSubcategories=false")));
        Assert.Equal(8, Count(await GetAsync(client, $"/api/v1/products?categoryId={Id(kolam)}")));
        Assert.Equal(12, Count(await GetAsync(client, "/api/v1/products?search=BASMATI")));
        Assert.Equal(3, Count(await GetAsync(client, "/api/v1/products?search=basmati%201"))); // 10, 11, 12
        Assert.Equal(1, Count(await GetAsync(client, "/api/v1/products?search=PRD-000013")));
        Assert.Equal(1, Count(await GetAsync(client, "/api/v1/products?search=BAS0007")));
        Assert.Equal(1, Count(await GetAsync(client, "/api/v1/products?search=_cubes%20100%25"))); // wildcards are literal
        Assert.Equal(0, Count(await GetAsync(client, "/api/v1/products?search=%25%25")));

        var firstKolam = (await GetAsync(client, "/api/v1/products?search=Kolam%2001"))["items"]![0]!;
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/products/{firstKolam["productId"]}/activation", new { isActive = false }), HttpStatusCode.OK);
        Assert.Equal(1, Count(await GetAsync(client, $"/api/v1/products?categoryId={Id(kolam)}&isActive=false")));
        Assert.Equal(21, Count(await GetAsync(client, "/api/v1/products?isActive=true")));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/v1/products?categoryId={Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/products?pageSize=1000")).StatusCode);
    }

    [Fact]
    public async Task ProductAndCategoryImagesAreValidatedStoredAndReplaced()
    {
        var owner = await fixture.OnboardAsync("prod-image");
        using var client = fixture.Client(owner.Token);
        var category = await CreateCategory(client, "Soap");
        var product = await CreateProduct(client, "Neem Soap", Id(category));
        var url = $"/api/v1/products/{product["productId"]}/image";

        var first = await ReadAsync(await client.PostAsync(url, ApiTestFiles.File(ShopTestData.Png, "soap.png", "image/png")), HttpStatusCode.OK);
        var firstUrl = new Uri(first["imageUrl"]!.GetValue<string>());
        Assert.Contains("/products/", firstUrl.AbsolutePath, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await fixture.Client().GetAsync(firstUrl.AbsolutePath)).StatusCode);

        byte[] exe = [0x4D, 0x5A, 0x90, 0x00, .. new byte[60]];
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync(url, ApiTestFiles.File(exe, "soap.png", "image/png"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync(url, ApiTestFiles.File("<svg onload='x'/>"u8.ToArray(), "soap.svg", "image/svg+xml"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync(url, ApiTestFiles.File(ShopTestData.Png, "soap.jpg", "image/jpeg"))).StatusCode);
        var tooBig = await ReadAsync(await client.PostAsync(url, ApiTestFiles.File([.. ShopTestData.Png, .. new byte[2 * 1024 * 1024]], "big.png", "image/png")), HttpStatusCode.BadRequest);
        Assert.Contains("2 MB", tooBig["errors"]!["file"]![0]!.GetValue<string>(), StringComparison.Ordinal);

        var second = await ReadAsync(await client.PostAsync(url, ApiTestFiles.File(ShopTestData.Png, "soap-new.png", "image/png")), HttpStatusCode.OK);
        Assert.NotEqual(firstUrl.AbsolutePath, new Uri(second["imageUrl"]!.GetValue<string>()).AbsolutePath);
        Assert.Equal(HttpStatusCode.NotFound, (await fixture.Client().GetAsync(firstUrl.AbsolutePath)).StatusCode); // replaced file removed
        Assert.Null((await ReadAsync(await client.DeleteAsync(url), HttpStatusCode.OK))["imageUrl"]);

        var categoryImage = await ReadAsync(await client.PostAsync($"/api/v1/product-categories/{Id(category)}/image", ApiTestFiles.File(ShopTestData.Png, "soap.png", "image/png")), HttpStatusCode.OK);
        var categoryUrl = new Uri(categoryImage["imageUrl"]!.GetValue<string>());
        Assert.Contains("/product-categories/", categoryUrl.AbsolutePath, StringComparison.Ordinal);
        Assert.Null((await ReadAsync(await client.DeleteAsync($"/api/v1/product-categories/{Id(category)}/image"), HttpStatusCode.OK))["imageUrl"]);
        Assert.Equal(HttpStatusCode.NotFound, (await fixture.Client().GetAsync(categoryUrl.AbsolutePath)).StatusCode);
    }

    [Fact]
    public async Task AttributesAreConfigurableAndAssignedToProducts()
    {
        var owner = await fixture.OnboardAsync("prod-attr");
        using var client = fixture.Client(owner.Token);
        var category = await CreateCategory(client, "Rice");

        var grade = await ReadAsync(await client.PostAsJsonAsync("/api/v1/product-attributes", new { attributeName = "Grade", dataType = "list", values = new[] { "Premium", "Standard" }, displayOrder = 1 }), HttpStatusCode.Created);
        Assert.Equal("grade", grade["attributeCode"]!.GetValue<string>());
        Assert.Equal(["Premium", "Standard"], grade["values"]!.AsArray().Select(v => v!["value"]!.GetValue<string>()));
        var origin = await ReadAsync(await client.PostAsJsonAsync("/api/v1/product-attributes", new { attributeName = "Country of Origin", dataType = "text", displayOrder = 2 }), HttpStatusCode.Created);
        Assert.Equal("country_of_origin", origin["attributeCode"]!.GetValue<string>());
        var variety = await ReadAsync(await client.PostAsJsonAsync("/api/v1/product-attributes", new { attributeName = "Variety", dataType = "list", isVariantDimension = true, displayOrder = 3 }), HttpStatusCode.Created);
        var colour = await ReadAsync(await client.PostAsJsonAsync("/api/v1/product-attributes", new { attributeName = "Colour", dataType = "list", values = new[] { "Red" } }), HttpStatusCode.Created);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/product-attributes", new { attributeName = "Bad", dataType = "number" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/product-attributes", new { attributeName = "Grade", attributeCode = "grade", dataType = "list" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/v1/product-attributes/{Aid(grade)}/values", new { value = " premium " })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/v1/product-attributes/{Aid(origin)}/values", new { value = "Punjab" })).StatusCode);
        var withBasmati = await ReadAsync(await client.PostAsJsonAsync($"/api/v1/product-attributes/{Aid(variety)}/values", new { value = "Basmati", displayOrder = 5 }), HttpStatusCode.OK);
        var basmatiValue = withBasmati["values"]![0]!["productAttributeValueId"]!.GetValue<Guid>();
        var premium = grade["values"]![0]!["productAttributeValueId"]!.GetValue<Guid>();
        var red = colour["values"]![0]!["productAttributeValueId"]!.GetValue<Guid>();

        // Assign at creation: a list value, a text value, and a variant dimension left open for variants.
        var product = await ReadAsync(await client.PostAsJsonAsync("/api/v1/products", new
        {
            productName = "India Gate Basmati",
            productCategoryId = Id(category),
            attributes = new object[]
            {
                new { productAttributeId = Aid(grade), productAttributeValueId = premium },
                new { productAttributeId = Aid(origin), textValue = " Punjab " },
                new { productAttributeId = Aid(variety) },
            },
        }), HttpStatusCode.Created);
        var assigned = product["attributes"]!.AsArray();
        Assert.Equal(["Grade=Premium", "Country of Origin=Punjab", "Variety="], assigned.Select(a => $"{a!["attributeName"]}={a["value"]?.GetValue<string>()}"));
        Assert.True(assigned[2]!["isVariantDimension"]!.GetValue<bool>());
        var productUrl = $"/api/v1/products/{product["productId"]}/attributes";

        // Invalid assignments: a value of another attribute, a value for a text attribute, duplicates, unknown attribute.
        Assert.NotNull(await ErrorsOf(client.PutAsJsonAsync(productUrl, new { attributes = new[] { new { productAttributeId = Aid(grade), productAttributeValueId = (Guid?)red } } }), "Attributes[0].ProductAttributeValueId"));
        Assert.NotNull(await ErrorsOf(client.PutAsJsonAsync(productUrl, new { attributes = new[] { new { productAttributeId = Aid(origin), productAttributeValueId = (Guid?)premium } } }), "Attributes[0].ProductAttributeValueId"));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(productUrl, new { attributes = new[] { new { productAttributeId = Aid(grade) }, new { productAttributeId = Aid(grade) } } })).StatusCode);
        Assert.NotNull(await ErrorsOf(client.PutAsJsonAsync(productUrl, new { attributes = new[] { new { productAttributeId = Guid.NewGuid() } } }), "Attributes[0].ProductAttributeId"));

        // Values and attributes in use cannot be deleted or change type; unused ones can.
        Assert.Equal("attribute_value_in_use", (await ReadAsync(await client.DeleteAsync($"/api/v1/product-attributes/{Aid(grade)}/values/{premium}"), HttpStatusCode.Conflict))["code"]!.GetValue<string>());
        Assert.Equal("attribute_in_use", (await ReadAsync(await client.DeleteAsync($"/api/v1/product-attributes/{Aid(grade)}"), HttpStatusCode.Conflict))["code"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/v1/product-attributes/{Aid(origin)}", new { attributeName = "Origin", dataType = "list" })).StatusCode);
        Assert.Equal(1, (await GetAsync(client, $"/api/v1/product-attributes/{Aid(grade)}"))["productCount"]!.GetValue<int>());

        // Replacing the set: Grade changes value, Origin is removed, Variety stays.
        var standard = grade["values"]![1]!["productAttributeValueId"]!.GetValue<Guid>();
        var replaced = await ReadAsync(await client.PutAsJsonAsync(productUrl, new
        {
            attributes = new object[] { new { productAttributeId = Aid(grade), productAttributeValueId = standard }, new { productAttributeId = Aid(variety), productAttributeValueId = basmatiValue } },
        }), HttpStatusCode.OK);
        Assert.Equal(["Grade=Standard", "Variety=Basmati"], replaced.AsArray().Select(a => $"{a!["attributeName"]}={a["value"]}"));
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/v1/product-attributes/{Aid(origin)}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.DeleteAsync($"/api/v1/product-attributes/{Aid(grade)}/values/{premium}")).StatusCode);

        // Inactive attributes stay where assigned but cannot be newly assigned.
        await ReadAsync(await client.PutAsJsonAsync($"/api/v1/product-attributes/{Aid(variety)}/activation", new { isActive = false }), HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync(productUrl, new { attributes = new[] { new { productAttributeId = Aid(variety), productAttributeValueId = (Guid?)basmatiValue } } })).StatusCode);
        var other = await CreateProduct(client, "Other Rice", Id(category));
        Assert.NotNull(await ErrorsOf(client.PutAsJsonAsync($"/api/v1/products/{other["productId"]}/attributes", new { attributes = new[] { new { productAttributeId = Aid(variety) } } }), "Attributes[0].ProductAttributeId"));
        Assert.Equal(2, (await GetArrayAsync(client, "/api/v1/product-attributes")).Count);
        Assert.Equal(3, (await GetArrayAsync(client, "/api/v1/product-attributes?includeInactive=true")).Count);
    }

    [Fact]
    public async Task PermissionsRestrictCatalogueOperations()
    {
        var owner = await fixture.OnboardAsync("prod-perms");
        using var ownerClient = fixture.Client(owner.Token);
        var category = await CreateCategory(ownerClient, "Tea");
        var product = await CreateProduct(ownerClient, "Masala Tea", Id(category));
        var attribute = await ReadAsync(await ownerClient.PostAsJsonAsync("/api/v1/product-attributes", new { attributeName = "Grade", dataType = "text" }), HttpStatusCode.Created);

        var sales = await fixture.CreateUserAsync("sales");
        var inventory = await fixture.CreateUserAsync("inventory");
        var cashier = await fixture.CreateUserAsync("cashier");
        var manager = await fixture.CreateUserAsync("manager");
        await fixture.AddMemberAsync(owner.TenantId, sales.UserId, "sales_staff");
        await fixture.AddMemberAsync(owner.TenantId, inventory.UserId, "inventory_manager");
        await fixture.AddMemberAsync(owner.TenantId, cashier.UserId, "cashier");
        await fixture.AddMemberAsync(owner.TenantId, manager.UserId, "shop_manager");
        var image = ApiTestFiles.File(ShopTestData.Png, "x.png", "image/png");

        using var cashierClient = fixture.Client(fixture.Token(cashier, owner.TenantId, owner.ShopId));
        Assert.Equal(HttpStatusCode.Forbidden, (await cashierClient.GetAsync("/api/v1/products")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashierClient.GetAsync("/api/v1/product-categories/tree")).StatusCode);

        using var inventoryClient = fixture.Client(fixture.Token(inventory, owner.TenantId, owner.ShopId));
        Assert.Equal(HttpStatusCode.OK, (await inventoryClient.GetAsync("/api/v1/products")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await inventoryClient.GetAsync("/api/v1/product-attributes")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await inventoryClient.PostAsJsonAsync("/api/v1/products", Product("X", Id(category)))).StatusCode);

        using var salesClient = fixture.Client(fixture.Token(sales, owner.TenantId, owner.ShopId));
        Assert.Equal(HttpStatusCode.Created, (await salesClient.PostAsJsonAsync("/api/v1/products", Product("Sales Tea", Id(category)))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await salesClient.PutAsJsonAsync($"/api/v1/products/{product["productId"]}/attributes", new { attributes = new[] { new { productAttributeId = Aid(attribute) } } })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await salesClient.PostAsJsonAsync("/api/v1/product-categories", new { categoryName = "Coffee" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await salesClient.DeleteAsync($"/api/v1/product-categories/{Id(category)}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await salesClient.PostAsJsonAsync("/api/v1/product-attributes", new { attributeName = "Size", dataType = "text" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await salesClient.PostAsync($"/api/v1/products/{product["productId"]}/image", image)).StatusCode);
        var permissions = (await GetArrayAsync(salesClient, "/api/v1/auth/permissions")).Select(p => p!.GetValue<string>()).ToList();
        Assert.DoesNotContain("products.categories.manage", permissions);
        Assert.DoesNotContain("products.images.manage", permissions);

        using var managerClient = fixture.Client(fixture.Token(manager, owner.TenantId, owner.ShopId));
        Assert.Equal(HttpStatusCode.Created, (await managerClient.PostAsJsonAsync("/api/v1/product-categories", new { categoryName = "Coffee" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await managerClient.PostAsJsonAsync("/api/v1/product-attributes", new { attributeName = "Size", dataType = "text" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await managerClient.PostAsync($"/api/v1/products/{product["productId"]}/image", ApiTestFiles.File(ShopTestData.Png, "x.png", "image/png"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await managerClient.PutAsJsonAsync($"/api/v1/products/{product["productId"]}/activation", new { isActive = false })).StatusCode);
    }

    [Fact]
    public async Task CataloguesAreIsolatedBetweenBusinesses()
    {
        var a = await fixture.OnboardAsync("cat-tenant-a");
        var b = await fixture.OnboardAsync("cat-tenant-b");
        using var clientA = fixture.Client(a.Token);
        using var clientB = fixture.Client(b.Token);
        var categoryA = await CreateCategory(clientA, "Rice");
        var productA = await CreateProduct(clientA, "Secret Rice", Id(categoryA), barcode: "1234567890123");
        var attributeA = await ReadAsync(await clientA.PostAsJsonAsync("/api/v1/product-attributes", new { attributeName = "Grade", dataType = "list", values = new[] { "A" } }), HttpStatusCode.Created);

        Assert.Equal(HttpStatusCode.NotFound, (await clientB.GetAsync($"/api/v1/product-categories/{Id(categoryA)}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.GetAsync($"/api/v1/products/{productA["productId"]}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.PutAsJsonAsync($"/api/v1/products/{productA["productId"]}/activation", new { isActive = false })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.GetAsync($"/api/v1/product-attributes/{Aid(attributeA)}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.DeleteAsync($"/api/v1/product-categories/{Id(categoryA)}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientB.PostAsync($"/api/v1/products/{productA["productId"]}/image", ApiTestFiles.File(ShopTestData.Png, "x.png", "image/png"))).StatusCode);
        Assert.Empty(await GetArrayAsync(clientB, "/api/v1/product-categories/tree"));
        Assert.Equal(0, Count(await GetAsync(clientB, "/api/v1/products?search=Secret")));

        // B cannot reach A's category or attribute by id, and codes, names and barcodes are per business.
        Assert.NotNull(await ErrorsOf(clientB.PostAsJsonAsync("/api/v1/products", Product("Steal", Id(categoryA))), "ProductCategoryId"));
        Assert.NotNull(await ErrorsOf(clientB.PostAsJsonAsync("/api/v1/product-categories", new { categoryName = "Child", parentCategoryId = Id(categoryA) }), "ParentCategoryId"));
        var categoryB = await CreateCategory(clientB, "Rice");
        Assert.Equal("RICE", categoryB["categoryCode"]!.GetValue<string>());
        var productB = await CreateProduct(clientB, "Secret Rice", Id(categoryB), barcode: "1234567890123");
        Assert.Equal("PRD-000001", productB["productCode"]!.GetValue<string>());
        Assert.NotNull(await ErrorsOf(clientB.PutAsJsonAsync($"/api/v1/products/{productB["productId"]}/attributes", new { attributes = new[] { new { productAttributeId = Aid(attributeA) } } }), "Attributes[0].ProductAttributeId"));
    }

    [Fact]
    public async Task DatabaseEnforcesCatalogueIntegrityAndIsolation()
    {
        var a = await fixture.OnboardAsync("cat-db-a");
        var b = await fixture.OnboardAsync("cat-db-b");
        using var clientA = fixture.Client(a.Token);
        using var clientB = fixture.Client(b.Token);
        var categoryA = Id(await CreateCategory(clientA, "Rice"));
        var productA = (await CreateProduct(clientA, "Rice", categoryA))["productId"]!.GetValue<Guid>();
        var categoryB = Id(await CreateCategory(clientB, "Rice"));
        var grade = await ReadAsync(await clientA.PostAsJsonAsync("/api/v1/product-attributes", new { attributeName = "Grade", dataType = "list", values = new[] { "A" } }), HttpStatusCode.Created);
        var colour = await ReadAsync(await clientA.PostAsJsonAsync("/api/v1/product-attributes", new { attributeName = "Colour", dataType = "list", values = new[] { "Red" } }), HttpStatusCode.Created);

        await using (var app = new NpgsqlConnection(ApiTestFixture.AppConnectionString))
        {
            await app.OpenAsync();
            await using var tx = await app.BeginTransactionAsync();
            await new NpgsqlCommand($"SELECT set_config('app.current_tenant_id','{b.TenantId}',true)", app, tx).ExecuteNonQueryAsync();
            Assert.Equal(0L, await new NpgsqlCommand($"SELECT count(*) FROM products WHERE product_id='{productA}'", app, tx).ExecuteScalarAsync());
            Assert.Equal(1L, await new NpgsqlCommand("SELECT count(*) FROM product_categories", app, tx).ExecuteScalarAsync());
            Assert.Equal(0L, await new NpgsqlCommand("SELECT count(*) FROM product_attributes", app, tx).ExecuteScalarAsync());
        }

        // A product of business B cannot point at business A's category.
        var crossCategory = $"INSERT INTO products(product_id,tenant_id,product_code,product_name,normalized_name,product_category_id,is_active,created_at,updated_at) VALUES(gen_random_uuid(),'{b.TenantId}','X1','x','x','{categoryA}',true,now(),now())";
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, (await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(crossCategory))).SqlState);
        // A subcategory cannot hang under another business's category, nor under itself.
        var crossParent = $"INSERT INTO product_categories(product_category_id,tenant_id,parent_category_id,category_code,category_name,normalized_name,display_order,is_active,created_at,updated_at) VALUES(gen_random_uuid(),'{b.TenantId}','{categoryA}','X','x','x',0,true,now(),now())";
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, (await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(crossParent))).SqlState);
        var selfParent = $"UPDATE product_categories SET parent_category_id = product_category_id WHERE product_category_id='{categoryB}'";
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(selfParent))).SqlState);
        // An assignment's value must belong to the assigned attribute.
        var wrongValue = $"INSERT INTO product_attribute_assignments(product_attribute_assignment_id,tenant_id,product_id,product_attribute_id,product_attribute_value_id,created_at) VALUES(gen_random_uuid(),'{a.TenantId}','{productA}','{Aid(grade)}','{colour["values"]![0]!["productAttributeValueId"]}',now())";
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, (await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(wrongValue))).SqlState);
        // Categories with products cannot be deleted even directly.
        var deleteUsed = $"DELETE FROM product_categories WHERE product_category_id='{categoryA}'";
        Assert.Equal(PostgresErrorCodes.RestrictViolation, (await Assert.ThrowsAsync<PostgresException>(() => ApiTestFixture.ExecuteAsync(deleteUsed))).SqlState);
    }

    private static Guid Id(JsonNode category) => category["productCategoryId"]!.GetValue<Guid>();

    private static Guid Aid(JsonNode attribute) => attribute["productAttributeId"]!.GetValue<Guid>();

    private static int Count(JsonNode page) => page["totalCount"]!.GetValue<int>();

    private static string[] Strings(JsonNode? array) => array!.AsArray().Select(x => x!.GetValue<string>()).ToArray();

    private static object Update(string name, string code, Guid? parent) => new { categoryName = name, categoryCode = code, parentCategoryId = parent };

    private static async Task<JsonNode?> ErrorsOf(Task<HttpResponseMessage> request, string field) =>
        (await ReadAsync(await request, HttpStatusCode.BadRequest))["errors"]![field];

    private static async Task<JsonNode> CreateCategory(HttpClient client, string name, Guid? parent = null, string? code = null, int displayOrder = 0) =>
        await ReadAsync(await client.PostAsJsonAsync("/api/v1/product-categories", new { categoryName = name, categoryCode = code, parentCategoryId = parent, displayOrder }), HttpStatusCode.Created);

    private static async Task<JsonNode> CreateProduct(HttpClient client, string name, Guid category, string? code = null, string? brand = null, string? barcode = null) =>
        await ReadAsync(await client.PostAsJsonAsync("/api/v1/products", Product(name, category, code, brand, barcode)), HttpStatusCode.Created);

    private static object Product(string name, Guid category, string? code = null, string? brand = null, string? barcode = null) =>
        new { productName = name, productCode = code, productCategoryId = category, brand, barcode };
}
