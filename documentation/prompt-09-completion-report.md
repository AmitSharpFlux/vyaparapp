# Prompt 09 Completion Report – Price Lists and Price History

Full module documentation: [pricing.md](pricing.md).

## Delivered

**Price lists per shop**
- Fields: name, code, description, type (retail, wholesale, distributor, special), currency, effective dates, default flag, active flag, created by, created and updated times.
- Create, edit, view, activate and deactivate; set default; copy (with an optional % adjustment and rounding).
- At most one active default list may apply to a shop on any date. The service enforces this and so does a PostgreSQL exclusion constraint. "Set default" replaces overlapping defaults explicitly and reports them.

**SKU prices**
- Each price is per SKU and per list, per selling unit, in the list's currency, with an optional minimum selling quantity and effective dates.
- A SKU can have a current price and scheduled future prices. Active ranges never overlap (exclusion constraint).
- Changes apply from today or later, never to past dates.
- Prices must be greater than 0 with at most 2 decimals, stored as `numeric(18,2)` and calculated with `decimal`.

**Price history**
- Every change is recorded in the same transaction as the price: previous and new price, previous and new minimum quantity, effective date, reason, user, time, source (manual, bulk, import or copy), list and SKU.
- History is append-only: rows are never updated by the application, the history RLS policies allow only `SELECT` and `INSERT`, and a trigger rejects `UPDATE`, `DELETE` and `TRUNCATE` for every database role.
- There is a SKU price history screen.

**Bulk updates**
- Percentage, fixed amount, or explicit prices (inline grid editing).
- Scope: a category with its subcategories, a product, chosen SKUs, or the whole list; with rounding and an effective date.
- The preview shows every affected SKU with old and new prices, and returns a token. Applying needs that token; it fails with `preview_outdated` if any price changed in between, and with `invalid_prices` if any new price would be zero or negative.

**Import and export**
- CSV/XLSX template.
- Row and column errors are reported, with an old → new preview.
- Commits are all-or-nothing and require a reason.
- Exports can be re-imported unchanged.

**Pricing engine**
- Resolves base prices for one or many SKUs in the active shop on a date, from the selected list or the shop's default.
- Results are typed: `priced`, `missing_price`, `no_price_list`, `price_list_not_applicable`, `sku_not_found` or `sku_inactive`.
- It never returns zero, and never falls back to another list, SKU or shop.
- It returns the price list item id and resolution time, for future order price locking.
- A documented extension point is ready for Prompt 10's customer-specific and customer-type pricing.

**Concurrency**
- Price changes lock the price list row inside the request transaction, so concurrent changes are applied in turn and history keeps a correct previous-price chain.

**Angular screens:** price list overview, create/edit, price grid with bulk editing and review, bulk update, import/export and SKU price history, plus a "Price lists" navigation item. Money is always shown with its currency (₹1,25,000.50).

**Permissions**
- New: `pricing.manage`, `pricing.history.view`, `pricing.bulk_update`, `pricing.import`, `pricing.export`. `pricing.view` already existed.
- Owner, manager and SaaS admin get all of them.
- Sales staff previously matched every `pricing.*` code. They now keep only their existing view/create/update mappings and receive none of the new permissions.

## Design decisions to review

1. **Price lists belong to one shop**, and every operation is limited to the active shop. Lists of other shops in the same business return 404; switch shop to work on them.
2. **A zero price is refused.** The spec says prices must not be negative; I also reject 0 because a zero price is almost always a data-entry mistake. Free items can be handled as discounts later.
3. **No retroactive price changes.** Changes apply from today (shop time zone) or later, so history always shows what actually applied on any past date and future orders can rely on it.
4. **A reason is required** when changing an existing price, and for every bulk update, import and removal. The first price of a SKU defaults to "Initial price".
5. **Legacy codes kept.** `pricing.create` and `pricing.update` already existed and are kept so existing role mappings stay intact, but nothing uses them; `pricing.manage` covers both.
6. **Price locking is prepared, not built.** Orders will store the resolved price row, price and time at the shop's lock point (the `order_price_lock_mode` setting already exists). Prices are never rewritten retroactively, so a stored order price stays valid.

## Fixes found while testing

1. A unit test found that the change routine treated a deactivated, previously scheduled price as current. A second removal, or a later price change, could then act on a dead row and write a duplicate history entry. It now considers only active rows.
2. Moving a price shortens one row and inserts another. EF may send the insert first, which would trip the overlap constraint mid-save. The exclusion constraints are therefore deferrable: the repository defers them during a save and re-checks them immediately after, so an overlap still returns 409 for that request.
3. In the price grid, an edit made on one page and confirmed from another page could have cleared that SKU's minimum quantity. The minimum is now captured when the price is edited.
4. The file-upload checks (size, extension, content signature) were extracted into a shared helper used by both the customer and price imports.

## Files

### Created

**Backend: domain and application**
- In `src/Vyapar.Domain/Entities/Pricing/`: `PriceList.cs`, `PriceListItem.cs`, `SkuPriceHistory.cs`
- `src/Vyapar.Application/Pricing/IPricingRepository.cs`

**Backend: infrastructure**
- `src/Vyapar.Infrastructure/Persistence/Configurations/Pricing/PricingConfigurations.cs`
- `src/Vyapar.Infrastructure/Persistence/Repositories/Pricing/PricingRepository.cs`
- `src/Vyapar.Infrastructure/Persistence/Migrations/20261205094743_AddPriceListsAndPriceHistory.cs` and its designer file

**Backend: API**
- In `src/Vyapar.Api/Modules/Pricing/`: `PriceListController.cs`, `PricingController.cs`, `PricingContext.cs`, `PricingRules.cs`, `PriceChangeSet.cs`, `PriceListService.cs`, `PriceListItemService.cs`, `PriceHistoryService.cs`, `BulkPriceUpdateService.cs`, `PriceImportService.cs`, `PricingEngineService.cs`
- DTOs in `src/Vyapar.Api/Modules/Pricing/DTOs/`: `CreatePriceListRequest.cs`, `UpdatePriceListRequest.cs`, `UpdateSkuPriceRequest.cs`, `BulkPriceUpdateRequest.cs`, `PriceListResponse.cs`, `PriceHistoryResponse.cs`, `BulkPricePreviewResponse.cs`, `ResolveSkuPriceRequest.cs`
- `src/Vyapar.Api/Modules/Files/TabularUpload.cs`

**Backend: tests**
- In `tests/Vyapar.Infrastructure.IntegrationTests/`: `PricingApiTests.cs`, `PricingRuleTests.cs`

**Frontend**
- In `src/app/features/pricing/`: `pricing.models.ts`, `price-list.service.ts`, `pricing.service.ts`, `pricing.routes.ts`, `pricing.spec.ts`
- Component folders in `src/app/features/pricing/`: `price-list/`, `price-list-form/`, `price-list-items/`, `bulk-price-update/`, `price-import/`, `sku-price-history/`

**Docs**
- `documentation/pricing.md`
- this report

### Modified

**Backend**
- `VyaparDbContext.cs`: DbSets, query filters, `btree_gist`
- `ProductSkuCatalogueConfigurations.cs`: SKU tenant key
- `AuthorizationConfigurations.cs`: permissions and the sales-staff rule
- `DependencyInjection.cs`
- `CatalogueChangeSaver.cs`: price list code and exclusion-violation mapping
- `VyaparDbContextModelSnapshot.cs`
- `PermissionCodes.cs`
- `CustomerImportService.cs`: uses the shared upload helper
- `Program.cs`: services and `TimeProvider`

**Frontend**
- `app.routes.ts`
- the application shell: Price lists navigation

**Docs**
- `database-schema.md`
- `authentication-authorization.md`

## Migration

`20261205094743_AddPriceListsAndPriceHistory`:
- enables `btree_gist`;
- adds the unique key `(tenant_id, product_sku_id)` on `product_skus`;
- creates `price_lists`, `price_list_items` and `sku_price_history`, with composite tenant foreign keys, unique and check constraints, and indexes;
- adds two deferrable exclusion constraints and the append-only history triggers and function;
- enables and forces RLS on all three tables (history: read and insert policies only);
- seeds 5 permissions and 15 role mappings.

It is applied to the local development database on port 55432, and to the test database on every test run.

## API endpoints

| Area | Endpoints |
|---|---|
| Price lists | `GET/POST /api/v1/price-lists`, `GET/PUT /price-lists/{id}`, `PUT /price-lists/{id}/activation`, `PUT /price-lists/{id}/default`, `POST /price-lists/{id}/copy` |
| SKU prices | `GET/PUT /price-lists/{id}/items`, `POST /price-lists/{id}/items/{skuId}/remove` |
| Bulk | `POST /price-lists/{id}/bulk-updates/preview`, `POST /price-lists/{id}/bulk-updates/apply` |
| Import/export | `GET /price-lists/import/template`, `POST /price-lists/{id}/import`, `GET /price-lists/{id}/export` |
| Pricing | `POST /pricing/resolve`, `GET /pricing/history` |

Parameters and permissions are in [pricing.md](pricing.md#api).

## Tests

**Backend: 122 passed, 0 failed (25 new).**
- 9 HTTP integration scenarios, run under the non-superuser role with RLS enforced. They cover:
  - several lists per shop, default overlap and replacement, copy, and the currency lock;
  - validation, scheduling, history and removal;
  - resolution: default and selected lists, missing price, no list, inactive list or SKU, and never zero;
  - bulk percentage, amount and set changes, the preview token, and negative-price rejection;
  - CSV/XLSX import validation and the export round trip;
  - 10 concurrent updates with an unbroken history chain;
  - permissions;
  - shop and business isolation;
  - database checks: append-only history (trigger and RLS), exclusion, check and foreign-key constraints.
- 16 unit cases for decimal arithmetic and rounding, price validation, the change algorithm, preview tokens and the shop time zone.

**Frontend: 39 passed, 0 failed (6 new).** The production build has no budget warnings.

**Manual smoke test** against the running API, using a fresh user:
- with no list, resolution returned `no_price_list` and no price;
- a Retail default list (INR, effective today) and a Wholesale list were created;
- a second overlapping default was refused with 409;
- prices were set (120 retail, 110 wholesale), and a negative price was refused;
- a +5 % bulk preview showed 120 → 126, and applying it changed one price;
- resolution gave 126 INR from the default list, and 110 from the selected wholesale list;
- history showed 3 rows with sources and reasons.

## Pending

- **Prompt 10:** customer-specific and customer-type pricing, plugged into the engine's candidate-list extension point.
- Quantity-based (tiered) prices beyond the single minimum selling quantity.
- GST and tax-inclusive or exclusive display.
- Order price locking itself, when orders exist; the engine output and the shop setting are ready.
- No approval workflow for large bulk changes.
- No scheduled-price notifications.
- Carried over: S3 storage, the production runtime database role, and other businesses' names under RLS.
