# Product Variants, SKUs, Units and Packaging

This module extends the [product catalogue](product-catalogue.md) from Prompt 07. A product is the general item (Rice). Its variants are versions of it (Basmati, Kolam). Packaging options define how it is sold (loose by kg, 1 kg packet, 25 kg bag). An SKU is one sellable combination of these, with its own code. Prices, orders and inventory are not part of this module.

## Product → variant → SKU

| Product | Variant | Packaging | SKU |
|---|---|---|---|
| Rice (base unit kg) | Basmati | 1 kg packet | RICE-BASMATI-1KG |
| Rice | Basmati | Loose, by kg, steps of 0.25 kg | RICE-BASMATI-LOOSE-KG |
| Rice | Kolam | 25 kg bag | RICE-KOLAM-25KG |
| Oil (base unit L) | — | Box of 12 × 1 L bottle | OIL-BOX12 |

**Variants are optional.**
- A product without variants has SKUs directly.
- Once a product has active variants, every new SKU must name one. The API never guesses a variant.

**Variant attributes reuse Prompt 07.**
- A product's attribute assignments with a product-level value (Grade = Premium) are shared by all its variants.
- Assignments without a value (Variety, Origin) are the product's open attributes, and each variant gives them its own values.
- Database rules:
  - `product_variant_attribute_values` has a composite FK to `product_attribute_assignments (tenant_id, product_id, product_attribute_id)`, so a variant can only use attributes assigned to its product;
  - a second composite FK guarantees that a list value belongs to its attribute.
- API rules:
  - two variants of a product cannot have identical attribute values;
  - an attribute that variants use cannot be removed from the product, or given a product-level value.
- `GET /products/{id}/variant-attributes` returns the open attributes and their allowed values, so the form can build its fields.

**Variant codes** are unique within a product: entered, or generated from the name (`Basmati` → `BASMATI`). They are used in generated SKU codes.

**Deactivation**
- Deactivating a variant also deactivates its SKUs; reactivating it does not reactivate them.
- An SKU can be reactivated only when its product, variant and packaging are all active.

## Units and conversion rules

- **Built-in units.** `measurement_units` holds 12 system units with `tenant_id NULL`, shared by every business and read-only:

  | Category | Units |
  |---|---|
  | Weight | kg, g, q, ton |
  | Volume | L, ml |
  | Count | pcs, packet, box, bag, bottle, dozen |
  | Length | supported; no units seeded yet |

- **Your own units.** A business can add units (for example `crate`), deactivate them, and change their name and symbol. A unit's code and category are fixed once created.
- **Decimals.** `allows_decimal` decides whether quantities in the unit may have decimals: kg, q, ton and L do; g, ml and the count units do not.
- **Conversions are data.** Each row in `unit_conversions` says "1 *from* = *factor* *to*". System rows: 1 kg = 1000 g, 1 q = 100 kg, 1 ton = 1000 kg, 1 L = 1000 ml, 1 dozen = 12 pcs.
- **How conversions are calculated.** `UnitConversionGraph` treats the rows as a graph and finds the shortest chain in either direction. For example, 2.5 q → g follows q → kg → g and gives 250,000; g → kg uses the inverse. Derived factors keep 10 decimal places (`numeric(24,10)`).
- **Only within one category.**
  - The service refuses to convert or link units of different categories (400).
  - The database enforces it too: each conversion row stores its category, and composite FKs on `(unit_id, unit_category)` require both units to have that category.
  - Units of the same category are not automatically convertible: packet → pcs has no conversion row, so it returns 409 `no_conversion`.
- **Adding a conversion** needs at least one of the business's own units. It is rejected when:
  - the two units are already connected, directly or through a chain (409 `conversion_exists`, with the existing factor), so stored factors can never contradict each other;
  - both units are built in (409 `system_units`).
- **Deleting a conversion** is refused (409 `conversion_in_use`) if any packaging option would lose the path to its product's base unit.

## Packaging workflow

1. **Set the product's base unit** (`products.base_unit_id`: kg for rice, L for oil, pcs for soap). This is the "default unit reference" deferred from Prompt 07. Packaging needs it (otherwise 409 `base_unit_required`), and it cannot change once packaging exists (409 `base_unit_in_use`).
2. **Add packaging options** (`product_packaging_options`) for the product, or for one variant only (`product_variant_id`):
   - **Loose:** the selling unit must convert to the base unit (rice by kg or g, not by pcs). `quantity_step` is the smallest increment: 0.25 kg, or by default 0.001 for decimal units and 1 otherwise. Units without decimals need whole steps.
   - **Fixed, contents in a unit:** `pack_quantity` of `pack_unit` (500 g, 25 kg), which must convert to the base unit.
   - **Fixed, contents in other packs:** `pack_quantity` whole inner packs (a box of 12 × 1 L bottles). The inner pack must be a fixed option of the same product, for the same variant or for all variants.
3. **Base quantity.** `base_quantity`, the content of one selling unit in the base unit, is derived from the conversion data when the option is saved. For example, a 500 g packet of a kg product holds 0.5, and a box of 12 one-litre bottles holds 12.
4. **Names** are generated when left empty ("500 g packet", "Loose (kg)", "Box of 12 × 1 L bottle") and are unique per product and variant scope.
5. **Locking.** Once SKUs or other packs use an option, its contents (type, units, quantities, step, variant) are locked (409 `packaging_in_use`), so existing SKUs never change meaning. The name and display order can still change. Used options can be deactivated but not deleted.

Database checks enforce the shape of each option:
- loose options have a step and no pack contents;
- fixed options have a positive quantity and exactly one of a pack unit or an inner pack;
- `base_quantity` is greater than 0;
- an option cannot contain itself.

### Order quantity rules

The API endpoint is `POST /product-skus/{id}/quantity-check`, backed by `ProductPackagingService.QuantityErrors`. The same rules are used by the future order entry:

| Packaging | Allowed quantities (in selling units) |
|---|---|
| Fixed | Whole packs only |
| Loose, unit allows decimals | Multiples of the step, up to 4 decimal places |
| Loose, unit without decimals | Whole numbers in multiples of the step |
| All | Between the SKU's minimum and its optional maximum |

The check returns the quantity in the base unit. For example, 3 × 500 g packets = 1.5 kg, and 4 × 25 kg bags = 100 kg.

An SKU's minimum and maximum order quantities must themselves satisfy these rules. The minimum defaults to 1 pack, or to one step for loose sales.

## SKUs and SKU generation rules

`product_skus` links a product, an optional variant and a packaging option.

**Uniqueness**
- At most one SKU per (product, variant, packaging) combination: `ux_product_skus_combination`, NULLS NOT DISTINCT.
- SKU codes are unique within the business (`ux_product_skus_tenant_id_sku_code`).
- Barcodes are unique within the business across SKUs, and are also checked against product-level barcodes.

**Manual codes** are upper-cased; letters, digits and `. _ / -` are allowed, up to 60 characters.

**Generated codes** are `{PRODUCT}-{VARIANT}-{PACK}`:
- **PRODUCT:** the product name, upper-cased, up to 12 characters.
- **VARIANT:** the variant code; omitted when there is no variant.
- **PACK** is one of:
  - for loose sales, `LOOSE-{unit}`;
  - for a pack measured in a unit, `{quantity}{unit}` (a decimal point becomes `P`, e.g. `0P5KG`);
  - for a pack of packs, `{selling unit}{count}` (e.g. `BOX12`).

The result is sanitized to `A–Z 0–9 -`. If the code is taken, `-2`, `-3`… is appended. `POST /products/{id}/skus/generate-code` previews a code without reserving it.

**Never overwritten**
- A duplicate code, barcode or combination is reported as a field error (400), and the existing SKU is untouched.
- Two simultaneous requests that collide are caught by the unique constraints and returned as 409.

**Bulk creation**
- `POST /products/{id}/skus/bulk` creates up to 100 SKUs (`ProductCatalogue:MaxSkusPerBulkRequest`), all or nothing.
- Errors are reported per item, for example `Items[1].ProductPackagingOptionId`.
- The Angular SKU section uses it to create every missing active variant × packaging combination.

**Editing:** code, barcode and order limits can change. Product, variant and packaging cannot; a different combination is a different SKU.

## Product selection and ambiguity

`GET /product-skus/match?query=…` (`ProductSelectionService`) is the reusable selection step for the future order entry.

**Matching**
1. An exact SKU code (case-insensitive) or exact barcode returns `status: "exact"` with `selectedSkuId`. This is the only case that is selected without asking.
2. Otherwise the query is split into words, with numbers separated from units ("basmati 5kg" → `basmati`, `5`, `kg`).
3. Every word must match somewhere in: product name or code, variant name or code, packaging name, or SKU code.
4. Only active and sellable SKUs are included. The result is capped at 50 (`MaxSkuMatches`), with `truncated` set when more matched.

**Statuses**

| Status | Meaning | `selectedSkuId` |
|---|---|---|
| `exact` | Exact code or barcode; `requiresConfirmation` is false | Set |
| `single` | One name match; must still be confirmed | Null |
| `ambiguous` | Several matches; the user must choose one | Null |
| `none` | No match | Null |

Matches are grouped by product, then variant. Each SKU includes its packaging description, units, base-unit content and quantity rules.

The Angular `app-sku-picker` component behaves the same way. It auto-selects only exact code or barcode matches. For anything else, the user must click a candidate and then press Confirm before it emits a selection.

`GET /product-skus/lookup?code=` is the exact-only lookup for barcode scanners. It returns 404 when nothing matches, and 409 in the rare case where one SKU's code equals another SKU's barcode.

## ER diagram

```mermaid
erDiagram
    products ||--o{ product_variants : "has"
    products ||--o{ product_packaging_options : "sold as"
    products ||--o{ product_skus : "sold through"
    products }o--|| measurement_units : "base unit"
    product_variants ||--o{ product_variant_attribute_values : "described by"
    product_attribute_assignments ||--o{ product_variant_attribute_values : "open attribute"
    product_attribute_values |o--o{ product_variant_attribute_values : "value"
    product_variants |o--o{ product_packaging_options : "restricts"
    product_packaging_options |o--o{ product_packaging_options : "inner pack"
    product_variants |o--o{ product_skus : "variant"
    product_packaging_options ||--o{ product_skus : "packaging"
    measurement_units ||--o{ product_packaging_options : "selling / pack unit"
    measurement_units ||--o{ unit_conversions : "from / to (same category)"

    measurement_units {
        uuid measurement_unit_id PK
        uuid tenant_id "null = system"
        varchar unit_code "unique per tenant + system"
        varchar unit_name
        varchar symbol
        varchar unit_category "weight|volume|count|length"
        bool allows_decimal
        bool is_active
    }
    unit_conversions {
        uuid unit_conversion_id PK
        uuid tenant_id "null = system"
        uuid from_unit_id FK "(unit, category)"
        uuid to_unit_id FK "(unit, category)"
        varchar unit_category
        numeric factor "24,10 > 0"
    }
    product_variants {
        uuid product_variant_id PK
        uuid tenant_id FK
        uuid product_id FK "(tenant, product)"
        varchar variant_code "unique per product"
        varchar variant_name "unique per product"
        bool is_active
    }
    product_variant_attribute_values {
        uuid product_variant_attribute_value_id PK
        uuid product_variant_id FK "(tenant, product, variant)"
        uuid product_attribute_id FK "(tenant, product, attribute) assignment"
        uuid product_attribute_value_id FK "same attribute"
        varchar text_value
    }
    product_packaging_options {
        uuid product_packaging_option_id PK
        uuid tenant_id FK
        uuid product_id FK
        uuid product_variant_id FK "null = all variants"
        varchar packaging_type "loose|fixed"
        varchar packaging_name
        uuid selling_unit_id FK
        numeric pack_quantity "18,4"
        uuid pack_unit_id FK
        uuid inner_packaging_option_id FK "same product"
        numeric quantity_step "18,4"
        numeric base_quantity "24,10"
        bool is_active
    }
    product_skus {
        uuid product_sku_id PK
        uuid tenant_id FK
        uuid product_id FK
        uuid product_variant_id FK "(tenant, product, variant)"
        uuid product_packaging_option_id FK "(tenant, product, packaging)"
        varchar sku_code "unique per tenant"
        varchar barcode "unique per tenant"
        numeric min_order_quantity "18,4 > 0"
        numeric max_order_quantity "≥ min"
        bool is_active
        timestamptz created_at
        timestamptz updated_at
    }
```

Every table uses UUID keys, snake_case names and `timestamptz` timestamps. All six new tables have forced RLS. Units and conversions use the shared-row policy `tenant_id IS NULL OR tenant_id = current_tenant_id()` for reading, and allow writes only for the business's own rows. The other four tables are strictly tenant-owned.

Every reference among variants, packaging and SKUs is a composite FK that includes `tenant_id` and `product_id`. So an SKU cannot combine one product with another product's variant or packaging, even through direct SQL.

## API

Base path: `/api/v1`. Errors use the problem-details format:

| Status | Meaning |
|---|---|
| 400 | Field errors |
| 403 | Missing permission |
| 404 | Not found, or the record belongs to another business |
| 409 | A business rule, with `code` |

| Method | Path | Permission | Purpose |
|---|---|---|---|
| GET | `/units?category=&includeInactive=` | products.view | System and business units |
| GET | `/units/{id}` | products.view | One unit |
| POST | `/units` | products.units.manage | Add a business unit |
| PUT | `/units/{id}` | products.units.manage | Edit a business unit (decimal handling only while unused) |
| PUT | `/units/{id}/activation` | products.units.manage | Activate or deactivate a business unit |
| GET | `/unit-conversions?category=` | products.view | Stored conversions |
| POST | `/unit-conversions` | products.units.manage | Add "1 from = factor to" |
| DELETE | `/unit-conversions/{id}` | products.units.manage | Delete a business conversion (409 if packaging depends on it) |
| GET | `/unit-conversions/convert?quantity=&fromUnitId=&toUnitId=` | products.view | Convert within a category |
| GET | `/products/{id}/variants?includeInactive=` | products.variants.view | List variants |
| GET | `/products/{id}/variant-attributes` | products.variants.view | Open attributes and values for variant forms |
| GET | `/product-variants/{id}` | products.variants.view | One variant |
| POST | `/products/{id}/variants` | products.variants.manage | Create a variant |
| PUT | `/product-variants/{id}` | products.variants.manage | Update name, code, description, order and attribute values |
| PUT | `/product-variants/{id}/activation` | products.variants.manage | Deactivating also deactivates its SKUs |
| GET | `/products/{id}/packaging` | products.skus.view | Packaging options |
| GET | `/product-packaging/{id}` | products.skus.view | One option |
| POST | `/products/{id}/packaging` | products.packaging.manage | Add a loose or fixed option |
| PUT | `/product-packaging/{id}` | products.packaging.manage | Edit (contents locked once used) |
| PUT | `/product-packaging/{id}/activation` | products.packaging.manage | Activate or deactivate |
| DELETE | `/product-packaging/{id}` | products.packaging.manage | Delete an unused option |
| GET | `/products/{id}/skus` | products.skus.view | All SKUs of a product |
| GET | `/product-skus?search=&productId=&productVariantId=&isActive=&page=&pageSize=` | products.skus.view | Paged search: code contains, or exact barcode |
| GET | `/product-skus/lookup?code=` | products.skus.view | Exact code or barcode |
| GET | `/product-skus/match?query=&includeInactive=` | products.skus.view | Selection candidates (see above) |
| GET | `/product-skus/{id}` | products.skus.view | One SKU |
| POST | `/products/{id}/skus` | products.skus.manage | Create an SKU |
| POST | `/products/{id}/skus/bulk` | products.skus.manage | Create several, all or nothing |
| POST | `/products/{id}/skus/generate-code` | products.skus.manage | Suggest a free code |
| PUT | `/product-skus/{id}` | products.skus.manage | Update code, barcode and order limits |
| PUT | `/product-skus/{id}/activation` | products.skus.manage | Activate (parents must be active) or deactivate |
| POST | `/product-skus/{id}/quantity-check` | products.skus.view | Validate a quantity and convert it to the base unit |

Product create and update (Prompt 07) now accept `baseUnitId`, and product responses include `baseUnit`.

## Permissions

The application checks permission codes, never role names. The mappings below are seeded data and can be changed.

| Permission | Owner | Manager | Sales staff | Inventory manager | Cashier |
|---|:-:|:-:|:-:|:-:|:-:|
| `products.variants.view` | ✓ | ✓ | ✓ | ✓ | |
| `products.variants.manage` | ✓ | ✓ | | | |
| `products.skus.view` (also packaging, selection, quantity check) | ✓ | ✓ | ✓ | ✓ | |
| `products.skus.manage` | ✓ | ✓ | | | |
| `products.units.manage` | ✓ | ✓ | | | |
| `products.packaging.manage` | ✓ | ✓ | | | |

SaaS Admin holds all permissions. Cashiers get SKU access when billing arrives; that decision is left to the billing prompt.

## Angular screens

These live in `features/products/`:

| Screen or component | What it does |
|---|---|
| Product details | New Variants, Packaging and SKUs sections, shown according to permissions |
| `product-variant-list` | Variants of the product |
| `product-variant-form` | Add or edit a variant; attribute fields are built from the product's open attributes |
| `product-packaging` | Loose or fixed options, a unit or an inner pack as contents, an optional variant restriction; the base-unit content is shown |
| `product-sku-list` | SKUs with packaging and quantity rules, a sellable state, and a "create all missing SKUs" button |
| `product-sku-form` | Generate the code; field-level duplicate errors; order limits checked live against the packaging rules |
| `unit-management` (`/products/units`) | Units by category, business units, conversions (the "to" list offers only units of the same category), and a converter |
| `sku-search` (`/products/skus`) | Barcode or code lookup, `app-sku-picker` for name search with confirmation, and a quantity checker |
| Product form | New base unit field |

## Local testing

```bash
docker start vyapar-test-postgres              # PostgreSQL on 55432 (see development-setup.md)
cd backend
dotnet build -p:UseSharedCompilation=false
dotnet test                                    # creates and migrates vyapar_api_tests itself

export ConnectionStrings__VyaparDatabase="Host=localhost;Port=55432;Database=vyapar;Username=vyapar;Password=vyapar_local_only"
dotnet ef database update --project src/Vyapar.Infrastructure --startup-project src/Vyapar.Infrastructure

cd ../frontend
npx ng test --watch=false
npx ng build
```

`ProductSkuCatalogueApiTests` runs the real API as a non-superuser database role (RLS enforced). It covers:
- units, chained and cross-category conversions;
- variants and open attributes;
- loose, fixed and nested packaging;
- SKU uniqueness, generation and bulk creation;
- barcode lookup;
- quantity rules;
- selection ambiguity;
- permissions;
- tenant isolation;
- database-level FK, unique, check and RLS enforcement.

`ProductSkuRuleTests` covers the conversion graph, the quantity rules and selection tokens without a database.

## SKU search

`GET /api/v1/product-skus?search=` splits the text into words. Every word must appear (case-insensitive) in one of these: the SKU code, the product name, the brand, the variant name or the packaging name. For example, `president apple` and `kitchen king 30kg` both work.

A single-word search also matches an exact barcode. The order form, the SKU pickers and the pricing screens all use this search.
