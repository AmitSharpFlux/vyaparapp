# Pricing: Price Lists and Price History

Prices are set per shop and per SKU through price lists (retail, wholesale, distributor, special). Every price change is recorded in an append-only history. A pricing engine resolves the base selling price of a SKU on a date, so later modules (orders, billing) never have to work it out themselves.

Customer-specific and customer-type pricing (Prompt 10), GST, discounts and orders are not part of this module.

## Architecture

| Layer | Location | Contents |
|---|---|---|
| Domain | `Vyapar.Domain/Entities/Pricing/` | `PriceList` (+ `PriceListTypes`), `PriceListItem`, `SkuPriceHistory` (+ `PriceChangeTypes`, `PriceChangeSources`) |
| Application | `Vyapar.Application/Pricing/IPricingRepository.cs` | Repository contract, search criteria, shop settings |
| Infrastructure | `Persistence/Configurations/Pricing/PricingConfigurations.cs` | Tables, keys, check constraints |
| Infrastructure | `Persistence/Repositories/Pricing/PricingRepository.cs` | Queries; price-list row lock; deferred overlap checks on save |
| API | `Vyapar.Api/Modules/Pricing/` | `PriceListController`, `PricingController`, and the services below |
| Web | `frontend/src/app/features/pricing/` | Overview, list form, price grid, bulk update, import/export, SKU history |

| Service | Responsibility |
|---|---|
| `PricingContext` | The active shop, its currency, and "today" in the shop's time zone. Lists of other shops are treated as not found. |
| `PriceChangeSet` | The one routine that changes prices and writes history. Used by manual edits, bulk updates, imports and copies. |
| `PriceListService` | Create, edit, activate, set default, copy |
| `PriceListItemService` | Price grid; set or remove one SKU's price |
| `BulkPriceUpdateService` | Preview, then apply |
| `PriceImportService` | Template, import (validate, then commit) and export |
| `PriceHistoryService` | History queries |
| `PricingEngineService` | Price resolution |
| `PricingRules` | Validation and decimal arithmetic |

Money uses `decimal` in C# and `numeric(18,2)` in PostgreSQL; floating point is never used. Quantities use `numeric(18,4)`.

## Price list workflow

1. **Create a list** for the active shop with:
   - a name and a code (generated from the name if empty, unique within the shop);
   - a type: `retail`, `wholesale`, `distributor` or `special`;
   - a currency (defaults to the shop's currency setting);
   - effective dates (start defaults to today in the shop's time zone; the end is optional);
   - optionally, the default flag.
2. **Exactly one default list per date.** At most one active default list may apply to a shop on any date. A conflicting create, activation or date change returns 409 `default_price_list_overlap`. **Set default** is the explicit way to replace a default: lists whose dates overlap stop being default, and the response names them. A PostgreSQL exclusion constraint (`btree_gist`, `daterange`) enforces the same rule in the database. Lists with non-overlapping dates can each be default for their own period, e.g. a festive list.
3. **Copy** creates a new, non-default list from the prices in effect on its start date. It can apply a percentage and rounding, and every copied price is recorded in history (source `copy`).
4. **Deactivating** a list removes it from price resolution. Prices and history are kept.
5. **Currency is fixed once a list has prices** (409 `currency_locked`); copy the list to change currency.
6. **Shop scope.** Lists belong to one shop. To work on another shop's prices, switch to that shop.

## SKU pricing structure

`price_list_items` holds the price of one SKU in one list for a date range: `selling_price` per selling unit of the SKU, an optional `min_selling_quantity`, `effective_from` and an optional `effective_to`.

- A SKU can have a current price and scheduled future prices in the same list.
- Active ranges never overlap. The service ensures this, and a deferrable exclusion constraint enforces it in the database.
- Prices are SKU-based: "Basmati Rice 1 kg" and "Basmati Rice 5 kg" are priced separately.

**Changing a price** sets it from a date: today by default, or a later date to schedule it. Past dates are refused, because history must show what actually applied. `PriceChangeSet` then:
- **updates the price row** that starts on that date, if there is one;
- otherwise **ends the current row the day before** and adds a new row. The new row runs until the next scheduled price, or the list's end date.

Setting the same price again is a no-op and records nothing.

**Removing a price** ends the current row (or deactivates it, if it starts that day) and cancels scheduled prices. It is recorded with change type `removed`.

**Validation**
- The price must be greater than 0, have at most 2 decimals, and be at most 1,000,000,000. Zero is refused deliberately, since a zero price is almost always a mistake.
- The minimum quantity must be greater than 0 with at most 4 decimals, and a whole number for SKUs sold in whole units.
- The effective date must fall within the list's dates.
- The SKU must be active.
- A reason is required when changing an existing price.

**Concurrency.** Every price change first locks the price list row (`SELECT … FOR UPDATE` inside the request transaction). Concurrent changes to one list are therefore applied one after another, and each history row records the true previous price. A test runs 10 parallel updates and checks the history chain is unbroken.

## Price history rules

`sku_price_history` gets one row per change, written in the same database transaction as the price change. A price change cannot be saved without its history row.

Each row records:
- the price list and SKU;
- the item it changed;
- the change type (`set` or `removed`) and source (`manual`, `bulk`, `import` or `copy`);
- the previous and new price, and the previous and new minimum quantity;
- the effective date;
- the reason, the user, and the time (UTC);
- for bulk updates, imports and copies, an `operation_id` grouping the operation's rows.

History is append-only at three levels:

| Level | What enforces it |
|---|---|
| Application | Rows are only ever inserted. |
| Row-level security | The table has only `SELECT` and `INSERT` policies, so the application role's `UPDATE` and `DELETE` match no rows. |
| Trigger | `trg_sku_price_history_append_only` raises an error for any `UPDATE`, `DELETE` or `TRUNCATE`, even from privileged roles. |

The history screen shows all changes of a SKU across the shop's lists, newest first: old and new price, date, source, user and reason.

## Bulk update workflow

1. **Describe the change.**
   - Mode:
     - `percentage`, e.g. +5 or −10;
     - `fixed_amount`, e.g. −2;
     - `set`, explicit prices for chosen SKUs (the grid's inline editing).
   - Scope: a category (including subcategories), a product, chosen SKUs, or the whole list.
   - Also: rounding (0.01, 0.05, 0.10, 0.50, 1, 5 or 10), an effective date, and a required reason.
   - Percentage and amount changes only affect SKUs that already have a price.
2. **Preview** (`POST …/bulk-updates/preview`) lists every affected SKU with old price, new price, difference and percentage. It also reports unchanged and unpriced counts, and any errors: a new price of zero or below is an error for that SKU. It returns a `previewToken`, a SHA-256 hash of exactly those changes.
3. **Confirm** (`POST …/bulk-updates/apply` with the token). The service locks the list, recomputes the plan and compares tokens:

   | Situation | Result |
   |---|---|
   | Any price changed since the preview | 409 `preview_outdated`; preview again |
   | Any new price is invalid | 409 `invalid_prices`; nothing is saved |
   | Otherwise | Every change is saved, with a history row each, under one operation id |

   At most 5,000 SKUs can be changed per operation.

## Import and export

- **Template:** `GET /price-lists/import/template?format=xlsx|csv`.
- **Import columns:** `SkuCode`* and `SellingPrice`*, plus optional `MinSellingQuantity` and `EffectiveFrom` (`yyyy-MM-dd`, `dd-MM-yyyy` or `dd/MM/yyyy`; empty means today).
- **Accepted prices:** `120`, `120.50`, `1,200.50`, `₹120`.
- **Limits:** 5 MB and 5,000 rows. The file content must match its extension.
- **Workflow:**
  - `commit=false` validates every row and reports errors by row and column (unknown SKU, invalid price, bad date, duplicate SKU for the same date). It also previews old → new prices and counts unchanged rows.
  - `commit=true&reason=…` imports all changes, with history (source `import`), only when no row has an error.
- **Export:** `GET /price-lists/{id}/export?format=&includeUnpriced=&asOf=` writes `SkuCode, ProductName, VariantName, PackagingName, SellingPrice, MinSellingQuantity, EffectiveFrom, EffectiveTo, CurrencyCode`. Exports use the import's column names, so an exported file can be edited and imported again; unchanged rows are reported as unchanged.

## Pricing resolution logic

`POST /pricing/resolve` takes one or more SKUs (up to 200) for the active shop, with an optional `priceListId` and `asOfDate` (defaults to today in the shop's time zone).

1. **Choose the candidate list.**
   - If a list was selected, it must belong to this shop, be active, and be in effect on the date. Otherwise the result is `price_list_not_applicable`.
   - If none was selected, the shop's active default list in effect on the date is used. If there is none, the result is `no_price_list`.
2. **Check the SKU.** It must exist in the business (otherwise `sku_not_found`) and be active (otherwise `sku_inactive`).
3. **Find the price.** The list must have an active price row for the SKU in effect on the date. Otherwise the result is `missing_price`.
4. **Return the result**:
   - `status`
   - SKU, price list and price list item ids
   - `sellingPrice` and `currencyCode`
   - minimum quantity and the row's effective dates
   - `asOfDate`
   - `pricingSource`: `default_price_list` or `selected_price_list`
   - a readable `message`
   - `resolvedAt`

There is never a fallback to zero, to another list, to another SKU or to another shop. When the status is not `priced`, `sellingPrice` is null. Internal callers can use `RequirePriceAsync`, which throws 409 `price_not_available` instead.

**Extended in Prompt 10:** the engine now also applies customer-specific prices, customer-type rules, customer price-list assignments and one-time overrides, all through a single evaluator. See [customer-pricing.md](customer-pricing.md).

### Preparing for price locking

- An order line should store the resolution's `priceListItemId`, `sellingPrice`, `currencyCode` and `resolvedAt` when the shop's lock point is reached. The shop settings already define that point: `order_price_lock_mode` is `at_confirmation` or `at_fulfillment`. Bulk orders store the agreed price for the whole order.
- Price changes never alter existing rows retroactively. They create new rows from today or later, so a stored order price stays valid and traceable to the row it came from.
- One-off bill discounts or overrides belong on the order, never in the price list. Any change to a price list goes through this module and is recorded in history.

## ER diagram

```mermaid
erDiagram
    shops ||--o{ price_lists : "has"
    price_lists ||--o{ price_list_items : "prices"
    product_skus ||--o{ price_list_items : "priced in"
    price_lists ||--o{ sku_price_history : "changes"
    product_skus ||--o{ sku_price_history : "changes"
    price_list_items |o--o{ sku_price_history : "row changed"

    price_lists {
        uuid price_list_id PK
        uuid tenant_id FK
        uuid shop_id FK "(tenant, shop)"
        varchar price_list_code "unique per shop"
        varchar price_list_name
        varchar price_list_type "retail|wholesale|distributor|special"
        char currency_code "ISO 4217"
        date effective_from
        date effective_to "null = open"
        bool is_default "one active default per shop and date (exclusion)"
        bool is_active
        uuid created_by_user_id
        timestamptz created_at
        timestamptz updated_at
    }
    price_list_items {
        uuid price_list_item_id PK
        uuid tenant_id FK
        uuid price_list_id FK "(tenant, list)"
        uuid product_sku_id FK "(tenant, sku)"
        numeric selling_price "18,2 > 0"
        numeric min_selling_quantity "18,4"
        date effective_from
        date effective_to "no overlap per list + SKU (exclusion)"
        bool is_active
        uuid created_by_user_id
        timestamptz created_at
        timestamptz updated_at
    }
    sku_price_history {
        uuid sku_price_history_id PK
        uuid tenant_id FK
        uuid price_list_id FK
        uuid product_sku_id FK
        uuid price_list_item_id FK
        varchar change_type "set|removed"
        varchar change_source "manual|bulk|import|copy"
        numeric previous_price
        numeric new_price
        date effective_from
        varchar reason
        uuid operation_id
        uuid changed_by_user_id
        timestamptz changed_at
    }
```

**Keys and constraints**
- All references are composite foreign keys that include `tenant_id`. `product_skus` gained the unique key `(tenant_id, product_sku_id)` so prices can reference SKUs this way.
- Check constraints:
  - type;
  - currency format;
  - end date not before start date;
  - positive price and quantity;
  - history consistency: `set` rows have a positive new price, `removed` rows have none.
- The two exclusion constraints are `DEFERRABLE INITIALLY IMMEDIATE`. The repository defers them during a save, then checks them at once, because moving a price both shortens one row and inserts another. An overlap therefore still fails that request with 409, not the commit.

**Row-level security** is forced on all three tables. Price lists and items use the tenant policy. History has a read policy and an insert policy only.

## API

Base path: `/api/v1`. Every operation is limited to the active business and shop.

| Status | Meaning |
|---|---|
| 400 | Field errors |
| 403 | Missing permission |
| 404 | Not found, or the list belongs to another shop |
| 409 | Business rule, with `code` |

| Method | Path | Permission | Purpose |
|---|---|---|---|
| GET | `/price-lists?search=&isActive=&priceListType=` | pricing.view | Lists of the active shop, default first, with the number of SKUs priced today |
| GET | `/price-lists/{id}` | pricing.view | One list |
| POST | `/price-lists` | pricing.manage | Create (409 if a default would overlap) |
| PUT | `/price-lists/{id}` | pricing.manage | Update; currency is fixed once prices exist |
| PUT | `/price-lists/{id}/activation` | pricing.manage | Activate or deactivate |
| PUT | `/price-lists/{id}/default` | pricing.manage | Make default; overlapping defaults are replaced and listed |
| POST | `/price-lists/{id}/copy` | pricing.manage | Copy with optional % adjustment and rounding |
| GET | `/price-lists/{id}/items?search=&categoryId=&productId=&prices=all\|priced\|unpriced&asOf=&page=&pageSize=` | pricing.view | SKUs with current and scheduled prices |
| PUT | `/price-lists/{id}/items` | pricing.manage | Set one SKU's price (now or scheduled) |
| POST | `/price-lists/{id}/items/{skuId}/remove` | pricing.manage | Remove a SKU's price from a date (reason required) |
| POST | `/price-lists/{id}/bulk-updates/preview` | pricing.bulk_update | Affected SKUs, old and new prices, token |
| POST | `/price-lists/{id}/bulk-updates/apply` | pricing.bulk_update | Apply exactly the previewed changes |
| GET | `/price-lists/import/template?format=` | pricing.import | Import template |
| POST | `/price-lists/{id}/import?commit=&reason=` | pricing.import | Validate or import a CSV/XLSX file |
| GET | `/price-lists/{id}/export?format=&includeUnpriced=&asOf=` | pricing.export | Export prices |
| POST | `/pricing/resolve` | pricing.view | Resolve SKU prices |
| GET | `/pricing/history?productSkuId=&priceListId=&page=&pageSize=` | pricing.history.view | Price changes, newest first |

## Permissions

The application checks permission codes, never role names. The mappings below are seeded data and can be changed.

| Permission | Owner | Manager | Sales staff | Inventory manager | Cashier |
|---|:-:|:-:|:-:|:-:|:-:|
| `pricing.view` | ✓ | ✓ | ✓ | | |
| `pricing.manage` | ✓ | ✓ | | | |
| `pricing.history.view` | ✓ | ✓ | | | |
| `pricing.bulk_update` | ✓ | ✓ | | | |
| `pricing.import` | ✓ | ✓ | | | |
| `pricing.export` | ✓ | ✓ | | | |

SaaS Admin holds all permissions.

`pricing.create` and `pricing.update` were seeded by an earlier prompt. They are kept so existing role mappings stay intact, but this module does not use them; `pricing.manage` replaces both.

Sales staff previously matched every `pricing.*` code. They now keep only their existing view, create and update mappings, so they gain none of the new pricing permissions.

## Angular screens

These live in `features/pricing/`, under the **Price lists** navigation item:

| Screen | What it does |
|---|---|
| `price-list` | Overview: currency, type, dates, default and in-effect status, priced count; make default, activate, copy (with %) |
| `price-list-form` | Create or edit a list; date validation; default option |
| `price-list-items` | Grid with debounced search, category and priced/unpriced filters and paging. Edit many prices inline (invalid or negative input flagged as you type), review old → new, give a reason and an effective date, then confirm. Shows scheduled prices, a History link per SKU, and Remove price |
| `bulk-price-update` | Percentage or amount, category scope, rounding, date, reason; preview table with old and new prices; confirm |
| `price-import` | Templates; check file (errors by row and column, old → new); import with a reason; export Excel or CSV |
| `sku-price-history` | Pick a SKU with the reusable SKU picker; all changes with old and new price, source, user and reason |

Amounts are always shown with their currency, using Indian digit grouping: ₹1,25,000.50.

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

`PricingApiTests` runs the real API as a non-superuser database role (RLS enforced). It covers:
- several lists per shop, default rules, set default and copy;
- validation, scheduling and history;
- price resolution and missing prices;
- bulk percentage, amount and set changes, with the preview token and negative-price rejection;
- CSV/XLSX import validation and export round trips;
- 10 concurrent updates;
- permissions;
- shop and business isolation;
- database checks: append-only history, exclusion constraints, check and foreign-key constraints, RLS.

`PricingRuleTests` covers the decimal arithmetic and rounding, price validation, the change algorithm, preview tokens and the shop time zone, without a database.
