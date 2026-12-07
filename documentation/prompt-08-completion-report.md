# Prompt 08 Completion Report – Variants, SKUs, Units and Packaging

Full module documentation: [product-variants-skus.md](product-variants-skus.md).

## Delivered

**Measurement units**
- 12 built-in units across weight, volume and count. Length is supported as a category, with no units seeded yet.
- Businesses can add their own units, with a flag for whether decimals are allowed.
- Conversions are stored as data (1 kg = 1000 g, 1 q = 100 kg, 1 ton = 1000 kg, 1 L = 1000 ml, 1 dozen = 12 pcs) and chained or inverted when used (q → g = × 100,000).
- Conversions only ever connect units of the same category. The service enforces this, and so does the database through composite FKs that include the category.
- A conversion that would duplicate or contradict an existing path is rejected.

**Variants**
- Create, edit, activate and deactivate. A product can have none, one or many.
- Variants take their attribute values from the product's open Prompt 07 attributes, and the form fields are built from those attributes.
- Two variants with identical values are rejected.
- Deactivating a variant also deactivates its SKUs.

**Packaging**
- Loose sale by a measurable unit, with a quantity step and decimals where the unit allows them.
- Fixed packs holding a quantity of a unit (500 g packet, 25 kg bag) or a number of inner packs (a box of 12 × 1 L bottles).
- Each option's content is stored in the product's new base unit, derived from the conversion data.
- Contents are locked once SKUs use the option. Packaging is separate from pricing.

**SKUs**
- One per product + variant + packaging combination, with a code and barcode unique in the business.
- Codes are entered, or generated as `PRODUCT-VARIANT-PACK` (e.g. RICE-BASMATI-1KG).
- Bulk creation is all-or-nothing. Duplicates are reported per field and never overwritten.
- Exact lookup by code or barcode; paged search.
- Minimum and maximum order quantities follow the packaging's quantity rules.

**Quantity rules**
- Whole packs for fixed packaging.
- Steps and decimals for loose sales, where the unit allows them.
- Minimum and maximum order limits.
- The quantity-check endpoint also returns the quantity converted to the base unit.

**Product selection**
- `match` only auto-selects an exact SKU code or barcode.
- Any match by name, even a single one, requires confirmation, and several matches are returned grouped by product and variant.
- The reusable Angular `app-sku-picker` requires the user to click a candidate and confirm it before it emits a selection.

**Angular**
- Variants, Packaging and SKUs sections on the product page.
- Variant form and SKU form.
- Unit management, with conversions and a converter.
- SKU search page: barcode lookup, name selection and a quantity check.
- Base unit field on the product form.

**Permissions**
- Six new codes: `products.variants.view`, `products.variants.manage`, `products.skus.view`, `products.skus.manage`, `products.units.manage`, `products.packaging.manage`.
- Owner, manager and SaaS admin get all six. Sales staff and inventory managers get the two view permissions. Cashiers get none for now.

## Design decisions to review

1. **Base unit on products.** Packaging contents need a unit to be measured in, so products gained an optional `base_unit_id`. This is the default unit deferred from Prompt 07. It is required before packaging can be added, and locked once packaging exists.
2. **Packaging is the source of the SKU's unit fields.** The spec lists selling unit, pack quantity, base unit and conversion factor as SKU fields. They are stored once, on the packaging option, and every SKU response includes them, instead of being copied onto each SKU. Because packaging contents are locked once SKUs use them, an SKU's meaning cannot drift.
3. **Variants define only open attributes.** Attributes with a product-level value (Grade = Premium) are shared by all variants. Only attributes assigned without a value are set per variant. A database FK to the product's assignment enforces this.
4. **A name match is never final.** Even when exactly one item matches by name, it is not auto-selected. The spec says never to guess; only an exact code or barcode is certain.
5. **Built-in conversions cannot be extended between two built-in units**, so the shared reference data stays consistent across businesses.

## Fixes found while testing

- Creating packaging failed with an EF tracking conflict. Units from the conversion graph are untracked copies, while the product's base unit was already tracked. The service now attaches the tracked instances.

## Files

### Created

**Backend: domain and application**
- In `src/Vyapar.Domain/Entities/Products/`: `MeasurementUnit.cs` (with `UnitConversion` and `UnitCategories`), `ProductVariant.cs` (with `ProductVariantAttributeValue`), `ProductPackagingOption.cs` (with `PackagingTypes`), `ProductSku.cs`
- In `src/Vyapar.Application/Products/`: `IUnitRepository.cs`, `IProductVariantRepository.cs`, `IProductPackagingRepository.cs`, `IProductSkuRepository.cs`

**Backend: infrastructure**
- `src/Vyapar.Infrastructure/Persistence/Configurations/Products/ProductSkuCatalogueConfigurations.cs`, including the unit and conversion seeds
- In `src/Vyapar.Infrastructure/Persistence/Repositories/Products/`: `UnitRepository.cs`, `ProductVariantRepository.cs`, `ProductPackagingRepository.cs`, `ProductSkuRepository.cs`
- `src/Vyapar.Infrastructure/Persistence/Migrations/20261205092057_AddProductVariantsSkusUnitsPackaging.cs` and its designer file

**Backend: API**
- In `src/Vyapar.Api/Modules/Products/`: `UnitController.cs`, `UnitService.cs`, `UnitConversionService.cs` (with `UnitConversionGraph`), `ProductVariantController.cs`, `ProductVariantService.cs`, `ProductPackagingController.cs`, `ProductPackagingService.cs`, `ProductSkuController.cs`, `ProductSkuService.cs`, `ProductSelectionService.cs`
- DTOs in `src/Vyapar.Api/Modules/Products/DTOs/`: `CreateUnitRequest.cs`, `CreateProductVariantRequest.cs`, `ProductPackagingRequests.cs`, `CreateProductSkuRequest.cs`, `UpdateProductSkuRequest.cs`, `ProductSkuResponse.cs`

**Backend: tests**
- In `tests/Vyapar.Infrastructure.IntegrationTests/`: `ProductSkuCatalogueApiTests.cs`, `ProductSkuRuleTests.cs`

**Frontend**
- In `src/app/features/products/`: `product-sku.models.ts`, `unit.service.ts`, `product-variant.service.ts`, `product-sku.service.ts`, `product-sku.spec.ts`
- Component folders in `src/app/features/products/`: `product-variant-list/`, `product-variant-form/`, `product-packaging/`, `product-sku-list/`, `product-sku-form/`, `unit-management/`, `sku-picker/`, `sku-search/`

**Docs**
- `documentation/product-variants-skus.md`
- this report

### Modified

**Backend**
- `Product.cs`: `BaseUnitId`
- `ProductCatalogueConfigurations.cs`: base-unit FK, and the assignment unique key
- `VyaparDbContext.cs`: DbSets and query filters
- `AuthorizationConfigurations.cs`: six permissions and the role rules
- `DependencyInjection.cs`
- `CatalogueChangeSaver.cs`: new constraint messages
- `ProductRepository.cs`: includes the base unit
- `VyaparDbContextModelSnapshot.cs`
- `PermissionCodes.cs`
- `ProductService.cs`: base unit validation and lock
- `ProductAttributeService.cs`: protects attributes that variants use
- Product DTOs: base unit fields
- `ProductCatalogueOptions.cs`, `Program.cs`, `appsettings.json`

**Frontend**
- `product.models.ts`
- `products.routes.ts`
- product form: base unit field
- product details: new sections
- product list: links to the new screens

**Docs**
- `product-catalogue.md`
- `database-schema.md`
- `authentication-authorization.md`

## Migration

`20261205092057_AddProductVariantsSkusUnitsPackaging`:
- adds `products.base_unit_id`;
- makes the product attribute assignment unique index a unique constraint, so it can be an FK target;
- creates `measurement_units`, `unit_conversions`, `product_variants`, `product_variant_attribute_values`, `product_packaging_options` and `product_skus`, with composite FKs, unique constraints (SKU code, barcode, combination, variant code and name, packaging name, unit code), check constraints (packaging shape, positive quantities and factors, max ≥ min) and trigram indexes;
- seeds 12 units, 5 conversions, 6 permissions and their role mappings;
- enables and forces RLS on all six tables.

It is applied to the local development database on port 55432, and to the test database on every test run.

## API endpoints

| Area | Endpoints |
|---|---|
| Units | `GET/POST /api/v1/units`, `GET/PUT /units/{id}`, `PUT /units/{id}/activation`, `GET/POST /unit-conversions`, `DELETE /unit-conversions/{id}`, `GET /unit-conversions/convert` |
| Variants | `GET/POST /products/{id}/variants`, `GET /products/{id}/variant-attributes`, `GET/PUT /product-variants/{id}`, `PUT /product-variants/{id}/activation` |
| Packaging | `GET/POST /products/{id}/packaging`, `GET/PUT/DELETE /product-packaging/{id}`, `PUT /product-packaging/{id}/activation` |
| SKUs | `GET/POST /products/{id}/skus`, `POST /products/{id}/skus/bulk`, `POST /products/{id}/skus/generate-code`, `GET /product-skus`, `GET /product-skus/lookup`, `GET /product-skus/match`, `GET/PUT /product-skus/{id}`, `PUT /product-skus/{id}/activation`, `POST /product-skus/{id}/quantity-check` |

Parameters and permissions are in [product-variants-skus.md](product-variants-skus.md#api).

## Tests

**Backend: 97 passed, 0 failed (22 new).**
- 9 HTTP integration scenarios, run under the non-superuser role with RLS enforced. They cover:
  - units and conversions, including chains, inverses, cross-category rejection and business units;
  - variants using open attributes;
  - packaging (loose, fixed, nested; base-unit rules);
  - SKU uniqueness, generation and bulk creation, and barcode lookup;
  - quantity rules for loose, packet and bag sales;
  - ambiguous, single and exact selection;
  - permissions across 5 roles;
  - tenant isolation;
  - database FK, unique, check and RLS enforcement.
- 13 unit cases for the conversion graph, quantity rules and selection tokens.

**Frontend: 33 passed, 0 failed (9 new).** These include component tests showing the SKU picker only auto-selects exact code matches. The production build has no budget warnings.

**Manual smoke test** against the running API, using a fresh user:
- 12 units listed; 2.5 q converted to 250,000 g; kg → L refused;
- Basmati and Kolam variants created;
- loose and 25 kg bag packaging created;
- bulk creation of 4 SKUs, with the duplicate combination refused;
- "rice" returned an ambiguous result with nothing selected, while an exact code was selected;
- 2.75 kg loose was valid, and 1.5 bags was rejected.

## Pending

- **Prompt 09:** pricing (kept separate from packaging, as required).
- Cashier access to SKUs, for billing.
- Stock in base units, for inventory.
- No per-shop packaging or SKU availability yet; the same approach planned for products would apply.
- No CSV/Excel import for variants and SKUs.
- No barcode check-digit validation, and no camera-based scanning; scanners that type the code work with the lookup box.
- No length units are seeded yet; the category is ready.
- Carried over: S3 storage, the production runtime database role, and other businesses' names under RLS.
