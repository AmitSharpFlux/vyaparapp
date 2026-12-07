# Prompt 07 Completion Report – Product Categories and Product Catalogue

Full module documentation: [product-catalogue.md](product-catalogue.md).

## Delivered

**Category hierarchy**
- Any number of levels, capped by configuration (default 5).
- Create, edit, view, list, search, activate and deactivate.
- Move a category with its whole subtree, with checks against cycles and over-deep trees.
- Codes are generated from the name, or entered.
- Names are unique among siblings.
- Display order and an optional image.
- Deactivating a category also deactivates its subcategories. Reactivating needs an active parent.
- A category with subcategories or products cannot be deleted. The API returns 409 with counts, and the database enforces the same rule with `RESTRICT`.

**Products**
- Each product is the general identity of an item, with:
  - a code, generated (`PRD-000001`, skipping manually used codes) or entered;
  - name, category, brand, description, barcode (unique per business) and image.
- Activation instead of deletion.
- Varieties, pack sizes, units and SKUs are left to Prompt 08.

**Search and listing**
- Pagination.
- Contains-search on name or code, and exact barcode.
- Filter by category, including subcategories (on by default), and by active status.
- Sort by name, code or creation date.
- Trigram GIN indexes keep search fast in large catalogues.

**Attributes**
- Business-defined attributes of type `list` (predefined values) or `text`, with a "varies by variant" flag for Prompt 08.
- Values can be added, renamed, reordered, activated and deactivated.
- Products are assigned attributes with a product-level value, or with no value to be set per variant later.
- Attributes and values in use cannot be deleted, and an attribute's type cannot change while it is in use.

**Images**
- Upload, replace and remove for products and categories, through the existing storage abstraction (local disk in development).
- Files are checked by content: PNG, JPEG or WebP only, 2 MB maximum.
- Only storage keys are kept in PostgreSQL. Replaced files are deleted, and a failed save removes the new file.

**Angular screens**
- Category list, category tree (expand and collapse, with a details panel), add/edit category, product list, add/edit product, product details (image and attribute editor), and attribute management.
- Debounced search, pagination, image preview before upload, and validation messages.
- Loading, error and empty states; permission-based visibility and route guards; a responsive layout.
- New Catalogue navigation section.

**Permissions**
- New: `products.categories.manage`, `products.attributes.manage`, `products.images.manage`. Owner, manager and SaaS admin receive them.
- Sales staff previously matched every `products.*` code. They are now limited to view, create, update and delete, so they do not gain the new manage permissions; their existing mappings are unchanged.

## Design decisions to review

1. **No default unit on products yet.** The spec asks for a "default unit reference (if available)", but no units table exists. Units belong with packaging and selling units in Prompt 08, so I did not add a placeholder column. A nullable FK can be added then.
2. **Shop availability is not built.** Products belong to the business, with the alternate key `(tenant_id, product_id)`. A per-shop availability table can reference them later, so products are never duplicated per shop.
3. **Category trees are processed in memory**, from one query per request, instead of recursive SQL. This assumes a business has at most a few thousand categories.
4. **Barcodes are free-form** (4–48 characters), so shops' internal codes work. No EAN/UPC check digit is enforced.
5. **The image validator is now shared.** `ShopLogoValidator` delegates to the new `Modules/Files/ImageUploadValidator`; behaviour for logos is unchanged.

## Files

### Created

**Backend: domain and application**
- In `src/Vyapar.Domain/Entities/Products/`: `ProductCategory.cs`, `Product.cs` (with `ProductCodeSequence`), `ProductAttribute.cs` (with values, assignments and data types)
- In `src/Vyapar.Application/Products/`: `IProductCategoryRepository.cs`, `IProductRepository.cs`, `IProductAttributeRepository.cs`

**Backend: infrastructure**
- `src/Vyapar.Infrastructure/Persistence/Configurations/Products/ProductCatalogueConfigurations.cs`
- In `src/Vyapar.Infrastructure/Persistence/Repositories/Products/`: `ProductCategoryRepository.cs`, `ProductRepository.cs`, `ProductAttributeRepository.cs`, `CatalogueChangeSaver.cs`
- `src/Vyapar.Infrastructure/Persistence/Migrations/20261205084414_AddProductCatalogue.cs` and its designer file

**Backend: API**
- In `src/Vyapar.Api/Modules/Products/`: `ProductCategoryController.cs`, `ProductController.cs`, `ProductAttributeController.cs`, `ProductCategoryService.cs`, `ProductService.cs`, `ProductAttributeService.cs`, `ProductImageService.cs`, `ProductCategoryIndex.cs`, `CatalogueText.cs`
- DTOs in `src/Vyapar.Api/Modules/Products/DTOs/`: `CreateProductCategoryRequest.cs`, `UpdateProductCategoryRequest.cs`, `ProductCategoryResponse.cs`, `CreateProductRequest.cs`, `UpdateProductRequest.cs`, `ProductSearchRequest.cs`, `ProductResponse.cs`, `ProductAttributeRequests.cs`
- `src/Vyapar.Api/Modules/Files/ImageUploadValidator.cs`
- `src/Vyapar.Api/Configuration/ProductCatalogueOptions.cs`

**Backend: tests**
- In `tests/Vyapar.Infrastructure.IntegrationTests/`: `ProductCatalogueApiTests.cs`, `ProductCatalogueRuleTests.cs`

**Frontend**
- In `src/app/features/categories/`: `product-category.models.ts`, `product-category.service.ts`, `categories.routes.ts`, plus the `product-category-list/`, `product-category-tree/` and `product-category-form/` folders
- In `src/app/features/products/`: `product.models.ts`, `product.service.ts`, `product-attribute.service.ts`, `products.routes.ts`, `product-catalogue.spec.ts`, plus the `product-list/`, `product-form/`, `product-details/` and `product-attribute-list/` folders
- `src/app/shared/image-picker/image-picker.component.ts`

**Docs**
- `documentation/product-catalogue.md`
- this report

### Modified

**Backend**
- `VyaparDbContext.cs`: DbSets and query filters
- `AuthorizationConfigurations.cs`: new permissions and the sales-staff scope
- `DependencyInjection.cs`
- `VyaparDbContextModelSnapshot.cs`
- `PermissionCodes.cs`
- `ShopLogoValidator.cs`: delegates to the shared validator
- `Program.cs`: services and options
- `appsettings.json`: `ProductCatalogue` section

**Frontend**
- `app.routes.ts`
- the application shell (Catalogue navigation)
- `shared/validation/form-validators.ts`: `problemDetail`

**Docs**
- `database-schema.md`
- `authentication-authorization.md`

## Migration

`20261205084414_AddProductCatalogue`:
- creates `product_categories`, `products`, `product_code_sequences`, `product_attributes`, `product_attribute_values` and `product_attribute_assignments`;
- adds composite FKs (`RESTRICT` for categories and attributes, `CASCADE` for a product's assignments and an attribute's values);
- adds per-business unique constraints, check constraints (data type, no self-parent, value-or-text) and search indexes, including two trigram GIN indexes;
- seeds 3 permissions and 9 role mappings;
- enables and forces RLS on all six tables.

It is applied to the local development database on port 55432, and to the test database on every test run.

## API endpoints

| Area | Endpoints |
|---|---|
| Categories | `GET/POST /api/v1/product-categories`, `GET /product-categories/tree`, `GET/PUT/DELETE /product-categories/{id}`, `PUT /product-categories/{id}/activation`, `POST/DELETE /product-categories/{id}/image` |
| Products | `GET/POST /products`, `GET/PUT /products/{id}`, `PUT /products/{id}/activation`, `GET/PUT /products/{id}/attributes`, `POST/DELETE /products/{id}/image` |
| Attributes | `GET/POST /product-attributes`, `GET/PUT/DELETE /product-attributes/{id}`, `PUT /product-attributes/{id}/activation`, `POST /product-attributes/{id}/values`, `PUT/DELETE /product-attributes/{id}/values/{valueId}` |

Parameters and permissions are in [product-catalogue.md](product-catalogue.md#api).

## Tests

**Backend: 75 passed, 0 failed (17 new).**
- 11 HTTP integration scenarios, run under the non-superuser role with RLS enforced.
- 6 unit cases for the category index and code generation.
- All 58 earlier tests still pass.

**Frontend: 24 passed, 0 failed (7 new).** The production build passes with no budget warnings.

**Manual smoke test** against the running API, using a fresh user:
- registered a shop;
- created Rice › Basmati Rice and a Grade attribute;
- created a product with Grade = Premium, which got code `PRD-000001`;
- uploaded a PNG; an executable renamed to `.png` was rejected;
- the tree showed the product count; search within the category worked;
- deleting the in-use category returned 409.

## Fixes found while testing

- A concurrent delete of a category that still had products could surface as a 500: PostgreSQL reports `RESTRICT` as `restrict_violation` (23001), not as a foreign-key violation. `CatalogueChangeSaver` now maps both to 409.

## Pending

- **Prompt 08:** variants and SKUs, packaging and selling units, and a default unit reference on products.
- No per-shop product availability yet (see design decision 2).
- No bulk import or export for products or categories yet. The customer import pipeline can be reused.
- No drag-and-drop reordering in the tree; order is set through the display-order field.
- Category data is not cached in Redis. Each catalogue request loads the business's categories; this is worth caching if categories reach the thousands.
- Carried over: S3 storage provider; production runtime database role; reading other businesses' names under RLS for users who belong to several.
