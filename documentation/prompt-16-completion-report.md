# Prompt 16: Optional Inventory Management (Completion Report)

## Summary

Inventory is now an optional, per-shop module. With it off (the default), orders, bulk fulfillment, invoices, returns and replacements work exactly as before. With it on:
- **Stock:** kept per SKU and warehouse in four buckets (on hand, reserved, damaged, defective). Available and total are shown separately everywhere.
- **Ledger:** every change is an append-only transaction with the previous and updated quantity, reference, user and date. The database refuses, at commit, any stock row that does not equal the sum of its transactions.
- **Orders:** confirmation reserves, completion or recorded fulfillment deducts (partial fulfillment deducts only the fulfilled quantity), and cancellation releases. Cancelling a recorded fulfillment restores its stock. Overselling is refused under concurrency unless the shop allows negative stock.
- **Returns:** completed returns put good units back into sellable stock, keep damaged and defective units apart, and write supplier returns out, all linked to the return.
- **Stock operations:** warehouses, stock-in with cost snapshots, adjustments (physical count, increase/decrease, damaged/defective, supplier return) with approval for stock-reducing ones, and atomic warehouse transfers.
- **Low stock and valuation:** thresholds per SKU and warehouse, a low-stock report and dashboard, `inventory.low_stock` outbox events dispatched by the worker, and FIFO and weighted-average valuation as of any date.

Full detail is in [inventory.md](inventory.md).

## Migrations

| Migration | Status |
|---|---|
| `20261208100756_AddInventoryManagement` | Applied to the local dev DB (port 55432) and the test DB. The Down migration was exercised and the migration re-applied. `has-pending-model-changes` reports none. |

What it does:
- creates 7 tables (`warehouses`, `inventory_stock`, `inventory_transactions`, `inventory_adjustments`, `warehouse_transfers`, `warehouse_transfer_items`, `outbox_messages`);
- adds 5 inventory columns to `shop_settings` and backfills a `MAIN` warehouse for shops that already had inventory on;
- adds the check constraints, composite tenant and shop FKs, unique indexes, and append-only, no-delete and no-truncate triggers;
- adds the functions `inventory_stock_guard()`, `inventory_stock_matches_ledger()` (deferred) and `inventory_documents_protect()`;
- adds forced RLS on every table except the outbox, plus the outbox SECURITY DEFINER functions;
- adds the new document sequence types and seeds the new permissions.

## Files

**Backend: created**
- Domain: `Vyapar.Domain/Entities/Inventory/Inventory.cs`
- Application: `Vyapar.Application/Inventory/IInventoryRepository.cs`
- Infrastructure:
  - `Persistence/Configurations/Inventory/InventoryConfigurations.cs`
  - `Persistence/Repositories/Inventory/InventoryRepository.cs` (including `OutboxStore`)
  - `Outbox/OutboxDispatcher.cs`
  - the migration and its designer file
- API (`Vyapar.Api/Modules/Inventory/`):
  - `InventoryLedger.cs` (`InventoryContext`, `InventoryLedger`)
  - `OrderInventoryService.cs`, `InventoryReturnGateway.cs`
  - `WarehouseService.cs`, `InventoryStockService.cs`, `InventoryTransactionService.cs`, `StockAdjustmentService.cs`, `WarehouseTransferService.cs`, `StockValuationService.cs`
  - `InventorySupport.cs`, `InventoryControllers.cs`, `DTOs/InventoryDtos.cs`
- Worker: `BackgroundJobs/Outbox/OutboxDispatcherService.cs`
- Tests: `Vyapar.Infrastructure.IntegrationTests/InventoryApiTests.cs`

**Backend: updated**
- `ShopSetting.cs`, `InvoiceNumbering.cs`
- `ShopSettingConfiguration.cs`, `BillingConfigurations.cs`, `AuthorizationConfigurations.cs`
- `VyaparDbContext.cs`, the model snapshot, `DependencyInjection.cs`
- `SalesReturnRepository.cs` (the deferred gateway was removed), `ISalesReturnRepository.cs`
- `PermissionCodes.cs`
- `OrderService.cs`, `OrderFulfillmentService.cs`, `BulkOrderAmendmentService.cs`
- `ShopSettingsService.cs`, `SalesReturnResolutionService.cs`
- the API and Worker `Program.cs`

**Frontend: created** (`frontend/src/app/features/inventory/`)
- `inventory.models.ts`, `inventory.service.ts`, `inventory.routes.ts`, `inventory.spec.ts`
- `shared/inventory-nav.component.ts`, `shared/sku-picker.component.ts`
- screens: `inventory-dashboard`, `stock-overview`, `stock-in`, `stock-adjustments`, `warehouse-transfers`, `transaction-history`, `low-stock-report`, `valuation-report`, `warehouses`, `inventory-settings`

**Frontend: updated**
- `app.routes.ts` (the `/inventory` route)
- the application shell (an **Inventory → Stock** navigation link)
- the placeholder `.gitkeep` was removed

**Docs**
- created: `inventory.md`, this report
- updated:
  - `orders.md`: the inventory limitation is resolved;
  - `sales-returns.md`: the gateway now posts stock;
  - `shop-management.md`, `database-schema.md`, `authentication-authorization.md`.

## APIs

All routes are under `/api/v1`. Full permission and error tables are in [inventory.md](inventory.md#api).

- **Settings:** `GET`/`PUT /inventory/settings` (enable or disable, rules, default warehouse, valuation method).
- **Warehouses:** `GET`/`POST /warehouses`, `GET`/`PUT /warehouses/{id}`, `POST /warehouses/{id}/activate` and `/deactivate`.
- **Stock:**
  - `GET /inventory/dashboard`, `GET /inventory/stock`, `GET /inventory/stock/skus/{skuId}`, `GET /inventory/warehouses/{id}/stock`;
  - `POST /inventory/stock-in`, `PUT /inventory/thresholds`, `GET /inventory/low-stock`.
- **History:** `GET /inventory/transactions`.
- **Valuation:** `GET /inventory/valuation`.
- **Adjustments:** `GET`/`POST /inventory/adjustments`, `GET /inventory/adjustments/{id}`, `POST …/approve`, `/reject`, `/cancel`.
- **Transfers:** `GET`/`POST /inventory/transfers`, `GET /inventory/transfers/{id}`, `POST …/complete`, `/cancel`.

## Test Results

| Suite | Result |
|---|---|
| Backend build (`TreatWarningsAsErrors`) | 0 warnings, 0 errors |
| Backend tests (`dotnet test`) | **186 / 186 passed**: 177 existing + 9 new `InventoryApiTests` |
| Frontend build (`ng build`) | Succeeded |
| Frontend tests (`ng test`) | **77 / 77 passed**: 69 existing + 8 new in `inventory.spec.ts` |

What the 9 inventory tests cover:
- **Inventory off:** orders untouched; enabling creates `MAIN`; negative stock is refused while off.
- **Orders:** reserve on confirm, oversell refused, deduct on completion, release on cancel, negative stock allowed, no-reservation mode.
- **Bulk fulfillment:** partial fulfillment deducts only the fulfilled 4 of 10; cancelling restores it with a `correction`; closing the remainder releases the rest.
- **Returns:** the good, damaged, defective and supplier-return dispositions each move the right bucket, linked to the return.
- **Transfers and adjustments:** atomic transfers, refusal beyond available stock, pending and cancelled transfers; approval flow, counts and damage; permissions.
- **Low stock:** one outbox event per crossing, claimed and dispatched through the worker's functions.
- **Valuation:** FIFO 100.00 against weighted average 75.00; transfers carry cost; as-of dates.
- **Concurrency:** of two competing confirmations exactly one wins; 10 parallel receipts all land and agree with the ledger.
- **Isolation and integrity:** cross-tenant access, RLS, the append-only ledger, and a direct stock UPDATE rejected at commit.

A defect was found and fixed while running the tests. The SKU and stock lookups filtered on a projected record, which EF cannot translate, so every stock-in failed with a generic 400. The queries now filter on the entities before projecting.

## Pending Decisions

1. **Single warehouse for orders and returns.** Orders reserve and deduct, and returns restock, at the shop's default warehouse only. There is no per-order or per-line warehouse choice. Is that enough for now?
2. **When normal orders deduct.** Normal (non-bulk) orders deduct at **Completed**. Bulk orders deduct per recorded fulfillment. Should normal orders deduct earlier, for example at Ready for collection or dispatch?
3. **Turning inventory on mid-flight.** Orders already confirmed while inventory was off are not back-filled. They start reserving or deducting at their next status change. Turning it off leaves existing reservations in place. Alternatives would be a one-off reconciliation, or blocking the switch while orders are open.
4. **Return cost and damaged stock.** Returns re-enter at the current average cost, as no cost is captured on the return. Damaged and defective stock is not valued. Should either be valued differently?
5. **Self-approval.** A user holding both `inventory.adjust` and `inventory.adjustments.approve` (owner or manager) can approve their own adjustment. Should a different approver be required?
6. **Returns completed before this prompt** keep `pending_inventory_module` and are not back-posted. Should they be posted once?
7. **Low-stock delivery.** Events reach the outbox and the worker, but the only handler logs them. Choose the channel (email, SMS, in-app) and the recipients for Prompt 17 or later.
8. **Outbox functions** are SECURITY DEFINER and owned by the migration role. Production deployments must run migrations as the table owner, not as the application role.
9. **Local configuration, not part of this work.** `backend/src/Vyapar.Api/appsettings.json` and `appsettings.Development.json` have uncommitted local edits (a connection string on port 55433, including a password). They were left untouched, and should not be committed.
10. **Git.** Still open from earlier: should the remote `master` branch be deleted, now that work is pushed to `main` only?

Prompt 17 has not been started.
