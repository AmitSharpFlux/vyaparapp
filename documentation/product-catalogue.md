# Product Catalogue

The catalogue holds the business's category tree, its products, and configurable product attributes. A product is the general identity of an item, such as "Basmati Rice" or "Neem Soap". Varieties, grades, pack sizes, selling units and SKUs are covered in [product-variants-skus.md](product-variants-skus.md) (Prompt 08); prices come later. One product is never duplicated per pack size. Products also have an optional base unit (`base_unit_id`, added in Prompt 08) in which pack contents are measured.

Nothing is seeded. Categories such as Rice › Basmati Rice are business data that each shop owner creates.

## Architecture

| Layer | Location | Contents |
|---|---|---|
| Domain | `Vyapar.Domain/Entities/Products/` | `ProductCategory`, `Product`, `ProductCodeSequence`, `ProductAttribute` (+ `ProductAttributeDataTypes`), `ProductAttributeValue`, `ProductAttributeAssignment` |
| Application | `Vyapar.Application/Products/` | `IProductCategoryRepository`, `IProductRepository` (+ `ProductSearchCriteria`), `IProductAttributeRepository` |
| Infrastructure | `Persistence/Configurations/Products/ProductCatalogueConfigurations.cs` | Tables, composite keys and FKs, unique and check constraints, search indexes |
| Infrastructure | `Persistence/Repositories/Products/` | The three repositories, plus `CatalogueChangeSaver`, which turns unique and FK races into 409 responses |
| API | `Vyapar.Api/Modules/Products/` | Controllers for categories, products and attributes; `ProductCategoryService`, `ProductService`, `ProductAttributeService`, `ProductImageService`; `ProductCategoryIndex` (in-memory tree); `CatalogueText` (normalization and generated codes); DTOs |
| API | `Vyapar.Api/Modules/Files/ImageUploadValidator.cs` | Image checks by file content, shared with shop logos |
| Web | `frontend/src/app/features/categories/` | Category list, tree and form; service; routes |
| Web | `frontend/src/app/features/products/` | Product list, form and details; attribute management; services; routes |
| Web | `frontend/src/app/shared/image-picker/` | Image picker with preview before upload |

### Tenant scope

- Every catalogue table has `tenant_id` and is isolated in three ways:
  - EF global query filters;
  - the DbContext's cross-tenant write guard;
  - PostgreSQL `FORCE ROW LEVEL SECURITY` policies.
- References between catalogue tables are composite `(tenant_id, …)` foreign keys. The database itself therefore rejects a product pointing at another business's category, a subcategory under another business's category, and an assignment whose value belongs to a different attribute.
- An id from another business behaves as if it does not exist: 404 for direct access, and a field error (400) when used as a reference in a request.

### Shop availability

Products belong to the business, not to a shop, so they are never duplicated across shops. `products` has the alternate key `(tenant_id, product_id)`. A later per-shop table, for example `product_shop_settings (tenant_id, product_id, shop_id, is_available, …)`, can reference it with composite FKs without changing products.

## Category hierarchy

- Categories form an adjacency list: each row has an optional `parent_category_id`. Depth is unlimited by design and capped by configuration (`ProductCatalogue:MaxCategoryDepth`, default 5 levels).
- For each request, the service loads the business's categories once into `ProductCategoryIndex`. It then computes levels, paths (`["Rice", "Basmati Rice"]`), subtrees and subtree heights in memory. Category counts are small, so this is cheaper and simpler than recursive SQL.

**Naming and codes**
- Names are unique among siblings (`ux_product_categories_sibling_name`, NULLS NOT DISTINCT, so top-level names are unique too). The same name can appear under different parents, for example Rice › Organic and Wheat › Organic.
- Codes are upper case and unique in the business. When none is given, the code is generated from the name: `Basmati Rice` → `BASMATI-RICE`. If that is taken, `-2`, `-3`… is appended. Names without Latin letters fall back to `CAT`.

**Moving a category** (changing its parent) moves its whole subtree. The move is rejected when:
- the new parent is the category itself or one of its descendants (a cycle);
- the moved subtree would exceed the maximum depth;
- an active category would move under an inactive one.

A database check also forbids a category being its own parent.

**Activation**
- Deactivating a category also deactivates all its subcategories. The response reports how many changed.
- Products keep their category, and can still be edited, while it is inactive.
- Inactive categories cannot receive new products or subcategories.
- Reactivating applies to that one category and needs an active parent (409 `parent_inactive`).

**Deletion**
- A category can be deleted only when it has no subcategories and no products. Otherwise the API returns 409 `category_in_use` with `subcategoryCount` and `productCount`.
- The database enforces the same rule: `ON DELETE RESTRICT` on both the parent FK and the product FK.

## Products

- **Code:** if none is entered, `PRD-000001`, `PRD-000002`… is generated from `product_code_sequences` with one atomic upsert per product. Generated numbers that collide with a manually entered code are skipped. Manual codes are upper-cased and may use letters, digits and `. _ / -`.
- **Uniqueness:** code and barcode are unique per business (`ux_products_tenant_id_product_code`, and `ux_products_tenant_id_barcode` filtered to non-null). The service reports duplicates as field errors (400); a race between two requests becomes a 409.
- **Barcode:** optional; 4–48 letters, digits or `-`. Internal shop codes are allowed, so no GTIN check digit is enforced.
- **Deletion:** products are never hard-deleted, because later orders and invoices will refer to them. They are deactivated instead (`products.delete`). Reactivating needs an active category.

### Search

`GET /products` supports:
- `search`: contains-match on the normalized name or the code, or an exact barcode match. LIKE wildcards are treated as literal characters.
- `categoryId`, with `includeSubcategories` (default true, using the in-memory subtree).
- `isActive`.
- `sortBy`: `name`, `code` or `createdAt`.
- Paging, up to 100 per page.

For large catalogues, `pg_trgm` GIN indexes on `normalized_name` and `product_code` serve the contains-search. B-tree indexes on `(tenant_id, product_category_id, is_active)`, `(tenant_id, normalized_name)` and `(tenant_id, created_at)` serve filtering and sorting.

## Attribute management

Attributes are rows, not columns, so a business can add Variety, Grade, Origin, Colour, Material and so on without a schema change.

| Table | Purpose |
|---|---|
| `product_attributes` | Definition: code (snake_case, generated from the name, fixed after creation), name, `data_type` (`list` or `text`, enforced by a check constraint), `is_variant_dimension`, display order, active flag |
| `product_attribute_values` | Predefined values of `list` attributes, unique per attribute (case and spacing ignored), each with its own active flag |
| `product_attribute_assignments` | Which attributes apply to a product. Each assignment holds a product-level value (a list value or text) or no value |

**Assignment values**
- With no value, an attribute marks a dimension whose value will be set per variant. Example: Rice has Variety, and each SKU will say Basmati or Kolam.
- `is_variant_dimension` flags attributes intended to distinguish variants, for the variant module.

**Database rules**
- The composite FK `(tenant_id, product_attribute_id, product_attribute_value_id)` → `product_attribute_values` guarantees an assigned value belongs to the assigned attribute.
- A check allows either a value id or text, never both.

**API rules**
- `PUT /products/{id}/attributes` replaces the product's full set: attributes not listed are removed.
- Inactive attributes and values stay on the products that already use them but cannot be newly assigned.
- An attribute used by products cannot be deleted or change type (409 `attribute_in_use`); deactivate it instead.
- A value used by products cannot be deleted (409 `attribute_value_in_use`).
- A list attribute has at most `MaxValuesPerAttribute` values (default 200).

## Product and category images

- Uploads go through `IFileStorageService`: the local disk in development (served under `/media`), S3 later.
- PostgreSQL stores only the storage key, in `products.image_storage_key` and `product_categories.image_storage_key`.
- `ImageUploadValidator` checks the file content (magic bytes), not the client's content type:
  - only PNG, JPEG and WebP are accepted; SVG is rejected because it can carry script;
  - the extension must match the content;
  - files are limited to `ProductCatalogue:MaxImageBytes` (2 MB).
- Each upload gets a new key: `tenants/{tenant}/products/{product}/image-{uuid}.{ext}` or `…/product-categories/{category}/…`. Replacing an image deletes the old file after the database update succeeds. If the database update fails, the new file is removed.
- Permissions: product images need `products.images.manage`; category images need `products.categories.manage`.
- The Angular image picker previews the chosen file (as an object URL) and checks its type and size before uploading.

## ER diagram

```mermaid
erDiagram
    tenants ||--o{ product_categories : owns
    product_categories ||--o{ product_categories : "parent of"
    product_categories ||--o{ products : contains
    products ||--o{ product_attribute_assignments : has
    product_attributes ||--o{ product_attribute_values : offers
    product_attributes ||--o{ product_attribute_assignments : "assigned as"
    product_attribute_values |o--o{ product_attribute_assignments : "value of"
    tenants ||--o| product_code_sequences : numbers

    product_categories {
        uuid product_category_id PK
        uuid tenant_id FK
        uuid parent_category_id FK "(tenant_id, parent) restrict"
        varchar category_code "unique per tenant"
        varchar category_name
        varchar normalized_name "unique per parent"
        varchar description
        varchar image_storage_key
        int display_order
        bool is_active
        timestamptz created_at
        timestamptz updated_at
    }
    products {
        uuid product_id PK
        uuid tenant_id FK
        varchar product_code "unique per tenant"
        varchar product_name
        varchar normalized_name "trigram index"
        uuid product_category_id FK "(tenant_id, category) restrict"
        varchar brand
        varchar description
        varchar image_storage_key
        varchar barcode "unique per tenant"
        bool is_active
        uuid created_by_user_id
        timestamptz created_at
        timestamptz updated_at
    }
    product_attributes {
        uuid product_attribute_id PK
        uuid tenant_id FK
        varchar attribute_code "unique per tenant"
        varchar attribute_name
        varchar data_type "list or text"
        bool is_variant_dimension
        int display_order
        bool is_active
    }
    product_attribute_values {
        uuid product_attribute_value_id PK
        uuid tenant_id FK
        uuid product_attribute_id FK
        varchar value
        varchar normalized_value "unique per attribute"
        int display_order
        bool is_active
    }
    product_attribute_assignments {
        uuid product_attribute_assignment_id PK
        uuid tenant_id FK
        uuid product_id FK "cascade"
        uuid product_attribute_id FK "restrict"
        uuid product_attribute_value_id FK "same attribute"
        varchar text_value
    }
    product_code_sequences {
        uuid tenant_id PK
        bigint last_value
    }
```

## API

Base path: `/api/v1`. All endpoints need a bearer token with an active business.

| Status | Meaning |
|---|---|
| 400 | Field errors |
| 403 | Missing permission |
| 404 | Not found, or the record belongs to another business |
| 409 | A business rule, with `code` (and `details` where useful) |

| Method | Path | Permission | Purpose |
|---|---|---|---|
| GET | `/product-categories` | products.view | Flat list in tree order. Query: `search`, `isActive`, `parentCategoryId`, `topLevelOnly` |
| GET | `/product-categories/tree` | products.view | Nested tree with own and total product counts (`includeInactive`) |
| GET | `/product-categories/{id}` | products.view | Category with level, path and counts |
| POST | `/product-categories` | products.categories.manage | Create a top-level category or subcategory |
| PUT | `/product-categories/{id}` | products.categories.manage | Update, rename or move |
| PUT | `/product-categories/{id}/activation` | products.categories.manage | Activate, or deactivate together with subcategories |
| DELETE | `/product-categories/{id}` | products.categories.manage | Delete an unused category (409 `category_in_use`) |
| POST / DELETE | `/product-categories/{id}/image` | products.categories.manage | Upload or replace, or remove, the category image |
| GET | `/products` | products.view | Paged search: `search`, `categoryId`, `includeSubcategories`, `isActive`, `sortBy`, `sortDirection`, `page`, `pageSize` |
| GET | `/products/{id}` | products.view | Product with category path and attributes |
| POST | `/products` | products.create | Create, optionally with `attributes` |
| PUT | `/products/{id}` | products.update | Update |
| PUT | `/products/{id}/activation` | products.delete | Activate or deactivate |
| GET | `/products/{id}/attributes` | products.view | The product's attributes |
| PUT | `/products/{id}/attributes` | products.update | Replace the product's attribute set |
| POST / DELETE | `/products/{id}/image` | products.images.manage | Upload or replace, or remove, the product image |
| GET | `/product-attributes` | products.view | Attributes with values (`includeInactive`) |
| GET | `/product-attributes/{id}` | products.view | Attribute with values and the number of products using it |
| POST | `/product-attributes` | products.attributes.manage | Create, optionally with initial `values` |
| PUT | `/product-attributes/{id}` | products.attributes.manage | Update name, type (only while unused), description, variant flag, order |
| PUT | `/product-attributes/{id}/activation` | products.attributes.manage | Activate or deactivate |
| DELETE | `/product-attributes/{id}` | products.attributes.manage | Delete an unused attribute (409 `attribute_in_use`) |
| POST | `/product-attributes/{id}/values` | products.attributes.manage | Add a value |
| PUT | `/product-attributes/{id}/values/{valueId}` | products.attributes.manage | Rename, reorder, activate or deactivate a value |
| DELETE | `/product-attributes/{id}/values/{valueId}` | products.attributes.manage | Delete an unused value (409 `attribute_value_in_use`) |

## Permissions

The application checks permission codes, never role names. The mappings below are seeded data and can be changed.

| Permission | Owner | Manager | Sales staff | Inventory manager | Cashier |
|---|:-:|:-:|:-:|:-:|:-:|
| `products.view` | ✓ | ✓ | ✓ | ✓ | |
| `products.create` | ✓ | ✓ | ✓ | | |
| `products.update` (including attribute assignments) | ✓ | ✓ | ✓ | | |
| `products.delete` (activate or deactivate) | ✓ | ✓ | ✓ | | |
| `products.categories.manage` | ✓ | ✓ | | | |
| `products.attributes.manage` | ✓ | ✓ | | | |
| `products.images.manage` | ✓ | ✓ | | | |

SaaS Admin holds all permissions. Sales staff previously matched every `products.*` code. They are now limited to the four listed, so they do not gain the new manage permissions; their existing mappings are unchanged.

## Configuration

These settings live in the `ProductCatalogue` section of `appsettings.json` and are validated at startup:

| Key | Default |
|---|---|
| `ProductCodePrefix` | `PRD-` |
| `ProductCodeDigits` | `6` |
| `MaxCategoryDepth` | `5` |
| `MaxImageBytes` | `2097152` |
| `MaxValuesPerAttribute` | `200` |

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

`ProductCatalogueApiTests` runs the real API as a non-superuser database role, so RLS is enforced. It covers:
- nesting, depth limits, cycles and moves;
- tree counts, category search and updates;
- deletion blocked by subcategories or products;
- cascading deactivation;
- product codes, barcodes and validation;
- search, sorting, paging and category filters;
- image validation, replacement and removal;
- attribute definitions, values, assignments and in-use rules;
- the role permission matrix;
- tenant isolation;
- database-level RLS, composite FKs, and check and restrict constraints.

`ProductCatalogueRuleTests` covers the category index and code generation without a database.
