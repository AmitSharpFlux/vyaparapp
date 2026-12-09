# Shop Registration and Business Settings

This module lets a business (tenant) register and manage its shops and configure per-shop business settings. It reuses the existing `tenants`, `shops`, `shop_settings`, authentication and tenant-resolution infrastructure.

## Shop and Tenant Relationship

- A **tenant** is the business account. It owns memberships (`tenant_users`), role assignments (`user_roles`) and one or more **shops**.
- Every shop belongs to exactly one tenant (`shops.tenant_id`). Each tenant has exactly one **default** shop (`ux_shops_default_per_tenant`). The default shop must be active (`ck_shops_default_is_active`).
- Each shop has at most one `shop_settings` row, linked by the composite key `(tenant_id, shop_id)`, so a settings row can never point at another tenant's shop.
- The **active shop** of a session is the `shop_id` claim in the access token. On every request `TenantResolutionMiddleware` confirms the user's active membership in the token's tenant, then uses the `shop_id` claim if that shop is still active in that tenant; otherwise it falls back to the default shop. A `shop_id` from another tenant is ignored.
- A tenant id is never accepted from a request body or URL. All shop queries are limited to the resolved tenant through EF Core query filters, the cross-tenant write guard in `VyaparDbContext`, and PostgreSQL row-level security. A shop in another tenant is reported as `404 Not Found`.

## Registration Workflow

### First shop (owner onboarding)

1. The user creates an account (`POST /api/v1/auth/register`) and signs in. With no business yet, login returns an empty tenant list and the app opens **Register your shop** (`/onboarding/shop`).
2. The user submits the shop form. `POST /api/v1/shops/register`, in one transaction:
   - creates the tenant (business name = legal name, or shop name if no legal name),
   - adds the user as an active member with the **Shop Owner** role,
   - creates the shop as the default shop, with default settings.
3. The response contains the shop and a new session (access token and refresh cookie) already scoped to the new business and shop.
4. If a logo was chosen, the client uploads it next (`POST /api/v1/shops/{shopId}/logo`). A rejected logo never undoes the registration; it can be uploaded again from the shop page.

`/shops/register` is refused with `409` when the session already has a business selected; further shops are added with `POST /api/v1/shops`.

### Additional shops

Users with `shops.manage` add shops to the current business with `POST /api/v1/shops` (UI: **Shops → Add shop**). A new shop is not the default unless the business has no shops. It gets its own settings row, seeded from the business's language, time zone and currency.

### Field rules

| Field | Required | Validation |
| --- | --- | --- |
| Shop name | Yes | max 200 |
| Business legal name | No | max 200 |
| Business type | Yes | `grocery_store`, `wholesale_grocery`, `retail_store`, `supermarket`, `general_store`, `other` |
| Owner name | Yes | max 200 |
| Mobile number | Yes | India: 10 digits starting 6–9, optional `+91`/`91`/`0`, stored as `+91XXXXXXXXXX`. Other countries: E.164 (`+` and 8–15 digits) |
| Email | Yes | valid email, stored lower case |
| Address, City, State, Country | Yes | max 500 / 100 / 100 / 100 |
| PIN code | Yes | India: 6 digits, not starting with 0. Other countries: 3–10 letters, digits, spaces or hyphens |
| GSTIN | No | 15 characters: state code (01–38, 97, 99), embedded PAN, entity code, `Z`, and a valid check character. Stored upper case |
| PAN | No | `AAAAA9999A`. Stored upper case. If a GSTIN is also given, the PAN must match characters 3–12 of the GSTIN |
| Logo | No | Uploaded separately; see below |
| Description | No | max 1000 |

GSTIN is optional because not every shop is GST-registered. The same rules run in the Angular form and in the API (`ShopProfileValidator`); the API is authoritative.

## Shop Profile Management

| Action | Rule |
| --- | --- |
| View shops / profile | `shops.view`. Inactive shops appear only with `includeInactive=true` |
| Update profile | `shops.manage` |
| Upload / remove logo | `shops.manage` |
| Activate / deactivate | `shops.manage`. The default shop cannot be deactivated; make another shop the default first |
| Make default | `shops.manage`. Only an active shop can be the default |
| Select active shop | `shops.view`. Only an active shop in the current business. Returns a new access token |

Deactivating a shop that a session is currently working in is allowed; that session falls back to the default shop on its next request.

## Logo Storage

- `IFileStorageService` (`Vyapar.Application/Storage`) abstracts file storage. `LocalFileStorageService` (`Vyapar.Infrastructure/Storage`) writes to `FileStorage:LocalRootPath` (default `storage/` under the API content root) for development. An S3 implementation can be added behind the same interface without changing callers.
- The database stores only the storage key (`shops.logo_storage_key`), for example `tenants/{tenantId}/shops/{shopId}/logo-{id}.png`. The response returns `logoUrl` built from `FileStorage:PublicBaseUrl`.
- Locally, files are served read-only at `/media/...` with `X-Content-Type-Options: nosniff` and `Content-Security-Policy: default-src 'none'`.
- Validation inspects the file's content, not the client-supplied content type: only PNG, JPEG and WebP signatures are accepted, and the file extension must match the detected type. SVG (which can contain script), executables and all other types are rejected. Maximum size is `ShopDefaults:MaxLogoBytes` (2 MB); requests are capped at 3 MB.
- Replacing a logo writes a new key and deletes the previous file after the database update succeeds. Storage keys are validated so they cannot leave the storage root.

## Shop Settings

Settings live in `shop_settings`, one row per shop. `PUT` replaces all sections at once. Viewing needs `shops.view`; changing needs `shop_settings.manage` (Shop Owner, Shop Manager, SaaS Admin). Users without it see the settings page read-only.

| Section | Setting | Column | Notes |
| --- | --- | --- | --- |
| General | Shop display name | `display_name` | Optional; the UI falls back to the shop name |
| | Default language | `default_language` | `en`, `hi`, `mr`, `gu`, `bn`, `ta`, `te`, `kn`, `ml`, `pa` |
| | Time zone | `time_zone` | Any IANA time zone, e.g. `Asia/Kolkata` |
| | Date format | `date_format` | `dd/MM/yyyy`, `dd-MM-yyyy`, `MM/dd/yyyy`, `yyyy-MM-dd`, `dd MMM yyyy` |
| | Currency | `currency_code` | `INR`, `USD`, `AED`, `NPR`, `BDT`, `LKR` |
| Billing | Invoice footer text | `invoice_footer_text` | max 500 |
| | Terms and conditions | `invoice_terms_text` | max 2000; copied onto each new invoice (an invoice can override it) |
| | Payment instructions | `invoice_payment_instructions` | max 1000, e.g. UPI ID or bank details; printed on invoices |
| | Show logo on invoice | `show_logo_on_invoice` | default on |
| | Default payment terms | `default_payment_terms_days` | 0–365 days; 0 = due on receipt |
| Tax | GST enabled | `gst_enabled` | Requires a GSTIN when on |
| | Default GST calculation mode | `default_tax_mode` | `inclusive` or `exclusive` |
| | Default business GSTIN | `shops.gst_number` | Not duplicated: the tax section reads and writes the shop's GSTIN. Must match the shop's PAN if one is set |
| Orders | Price-locking method | `order_price_lock_mode` | `at_confirmation` (default) or `at_fulfillment` |
| | Require owner confirmation | `require_order_confirmation` | default on |
| | Allow partial fulfillment | `allow_partial_fulfillment` | default on |
| Inventory | Inventory management | `inventory_enabled` | default off; turning it on creates a `MAIN` warehouse if none exists |
| | Allow negative stock | `allow_negative_stock` | default off; can only be on while inventory is enabled |
| | Low-stock alerts | `low_stock_alerts_enabled` | default on (Prompt 16) |
| | Reserve stock on confirmation | `reserve_stock_on_confirmation` | default on (Prompt 16) |
| | Adjustment approval | `require_adjustment_approval` | default on (Prompt 16) |
| | Valuation method | `stock_valuation_method` | `weighted_average` (default) or `fifo` (Prompt 16) |
| | Default warehouse | `default_warehouse_id` | must be an active warehouse of the shop (Prompt 16) |

Invoice numbering (prefix, sequence, financial-year suffix) moved out of shop settings in Prompt 14 to `invoice_number_settings`, managed at `/api/v1/invoice-numbering` with its own permission and audit log; see [invoices-payments.md](invoices-payments.md#invoice-numbering). The former `invoice_prefix`/`invoice_sequence` values were migrated there. No GST rates are stored or hard-coded here; product tax rates belong to the GST module. The order, billing and inventory modules read these settings. Inventory settings can also be managed at `/api/v1/inventory/settings`; see [inventory.md](inventory.md#settings).

**Defaults for new shops** come from configuration (`ShopDefaults` in `appsettings.json`: country, language, time zone, date format, currency, invoice prefix, maximum logo size). Every value can be changed per shop afterwards. The option lists above are served by `GET /api/v1/shops/reference-data`, so the UI never hard-codes them.

## API Endpoints

All endpoints require a bearer token. Unless noted, the session must have a business selected (`tenant_id` claim); otherwise the API returns `403`.

| Method | Route | Permission | Purpose |
| --- | --- | --- | --- |
| GET | `/api/v1/shops/reference-data` | Signed in | Business types, languages, date formats, currencies, GST modes, price-lock modes, logo limits |
| POST | `/api/v1/shops/register` | Signed in, **no** business selected | First-time registration: business, owner membership, default shop, new session |
| POST | `/api/v1/shops` | `shops.manage` | Register an additional shop |
| GET | `/api/v1/shops?includeInactive=false` | `shops.view` | Shops of the current business |
| GET | `/api/v1/shops/current` | `shops.view` | The active shop |
| GET | `/api/v1/shops/{shopId}` | `shops.view` | Shop by id |
| PUT | `/api/v1/shops/{shopId}` | `shops.manage` | Update profile |
| POST | `/api/v1/shops/{shopId}/logo` | `shops.manage` | Upload or replace logo (`multipart/form-data`, field `file`) |
| DELETE | `/api/v1/shops/{shopId}/logo` | `shops.manage` | Remove logo |
| PUT | `/api/v1/shops/{shopId}/activation` | `shops.manage` | Body `{ "isActive": bool }` |
| PUT | `/api/v1/shops/{shopId}/default` | `shops.manage` | Make the shop the default |
| POST | `/api/v1/shops/{shopId}/select` | `shops.view` | Select the active shop; returns `AuthResponse` and sets the refresh cookie |
| GET | `/api/v1/shops/current/settings` | `shops.view` | Settings of the active shop |
| GET | `/api/v1/shops/{shopId}/settings` | `shops.view` | Settings of a shop |
| PUT | `/api/v1/shops/{shopId}/settings` | `shop_settings.manage` | Replace all settings |

The existing `POST /api/v1/auth/select-shop` still works and uses the same service; `/shops/{shopId}/select` additionally returns `409` for an inactive shop.

**Errors** use RFC 7807 problem details: `400` with field `errors` for validation (keys such as `Gstin` or `Tax.BusinessGstin`), `401` for an invalid token or a business the user is not a member of, `403` for a missing permission, `404` for a shop that does not exist in the current business, and `409` for rule violations such as deactivating the default shop.

## Permissions

New permissions, seeded by migration `AddShopProfileAndBusinessSettings`:

| Permission | SaaS Admin | Shop Owner | Shop Manager | Cashier | Sales Staff | Inventory Manager |
| --- | --- | --- | --- | --- | --- | --- |
| `shops.view` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `shops.manage` | ✓ | ✓ | – | – | – | – |
| `shop_settings.manage` (existing) | ✓ | ✓ | ✓ | – | – | – |

There is no per-shop staff assignment yet: a member's permissions apply to every shop of the business.

## Database Changes

Migration `20261205074334_AddShopProfileAndBusinessSettings` only adds what was missing.

`shops` — new nullable columns: `legal_business_name varchar(200)`, `owner_name varchar(200)`, `pan_number varchar(10)`, `logo_storage_key varchar(500)`, `description varchar(1000)`. New index `ix_shops_tenant_id_is_active (tenant_id, is_active)`. New check `ck_shops_default_is_active`. Business type reuses the existing `shop_type`; mobile number reuses `phone_number`; GSTIN reuses `gst_number`.

`shop_settings` — new columns: `display_name varchar(200)`, `time_zone varchar(100)`, `date_format varchar(30)`, `currency_code varchar(10)`, `invoice_footer_text varchar(500)`, `show_logo_on_invoice bool default true`, `default_payment_terms_days int default 0`, `order_price_lock_mode varchar(30) default 'at_confirmation'`, `require_order_confirmation bool default true`, `allow_partial_fulfillment bool default true`, `allow_negative_stock bool default false`. New checks for tax mode, price-lock mode, `invoice_sequence >= 0` and payment terms 0–365. Existing rows are backfilled with language, time zone and currency from their tenant, and default date format and tax mode.

`permissions` / `role_permissions` — `shops.view` and `shops.manage` with the role mappings above (fixed ids, idempotent).

No new tables. Existing tenant-isolation RLS policies on `shops` and `shop_settings` cover the new columns.

## Angular Screens

All under `frontend/src/app/features/shops/`:

| Screen | Route | Component |
| --- | --- | --- |
| Shop registration (onboarding) | `/onboarding/shop` | `shop-registration.component.ts` |
| Add shop | `/shops/new` | `shop-registration.component.ts` |
| Shop list | `/shops` | `shop-list.component.ts` |
| Shop profile / details | `/shops/:shopId` | `shop-profile.component.ts` |
| Edit shop | `/shops/:shopId/edit` | `shop-edit.component.ts` (uses `shop-form.component.ts`) |
| Shop settings | `/shops/:shopId/settings`, `/shops/current/settings` | `shop-settings.component.ts` |
| Shop selector | Application header | `shop-selector.component.ts` |

Routes are protected by `permissionGuard`, and action buttons appear only for users with the matching permission. The API enforces every permission regardless of what the UI shows. Shared page styles live in `src/app/shared/styles/_ui.scss`.

## Local Testing

### Automated

```powershell
# PostgreSQL for integration tests on port 55432 (any PostgreSQL 16+ works)
docker run -d --name vyapar-test-postgres -e POSTGRES_USER=vyapar -e POSTGRES_PASSWORD=vyapar_local_only -e POSTGRES_DB=vyapar -p 55432:5432 postgres:18-alpine

cd backend
dotnet test tests/Vyapar.Infrastructure.IntegrationTests

cd ../frontend
npm test -- --watch=false
```

Set `VYAPAR_TEST_POSTGRES_PORT` to use another port. `ShopManagementApiTests` run the real HTTP pipeline against a fresh `vyapar_prompt05_tests` database. The API connects as a non-superuser role (`vyapar_app_test`) so row-level security is enforced, as in production.

### Manual

1. Start PostgreSQL and Redis, apply migrations (`dotnet ef database update --project src/Vyapar.Infrastructure --startup-project src/Vyapar.Infrastructure`), run the API and `npm start`.
2. Open `http://localhost:4200`, create an account and sign in. You land on **Register your shop**.
3. Register a shop with a logo. GSTIN `27AAPFU0939F1ZV` with PAN `AAPFU0939F` is a valid test pair.
4. Under **Shops**, add a second shop, switch between shops in the header selector, deactivate the non-default shop, and make a shop the default.
5. Under **Shop settings**, change settings. Try enabling GST without a GSTIN to see validation.
6. To check permissions, add a second user to the business as a cashier (there is no invite screen yet):
   ```sql
   INSERT INTO tenant_users(tenant_user_id,tenant_id,user_id,membership_status,joined_at,created_at)
   VALUES (gen_random_uuid(), '<tenant_id>', '<user_id>', 'active', now(), now());
   INSERT INTO user_roles(user_role_id,tenant_id,user_id,role_id,created_at)
   VALUES (gen_random_uuid(), '<tenant_id>', '<user_id>', '00000000-0000-0000-0000-000000000004', now());
   ```
   The cashier can view shops and settings, but cannot add or edit shops or change settings.
