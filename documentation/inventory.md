# Inventory Management

Inventory is **optional per shop**. With it off (the default), orders, bulk fulfillment, invoices, returns and replacements work exactly as before: there are no stock checks and nothing is recorded. With it on, stock is kept per **SKU and warehouse**, and every change is a row in an append-only ledger.

There is no purchasing workflow. Stock arrives through *stock-in* (opening stock or goods received, with a cost per unit) and adjustments.

## Contents

- [Settings](#settings)
- [Warehouses](#warehouses)
- [Stock model](#stock-model)
- [Transaction types](#transaction-types)
- [Order and fulfillment integration](#order-and-fulfillment-integration)
- [Return integration](#return-integration)
- [Stock-in](#stock-in)
- [Adjustments](#adjustments)
- [Transfers](#transfers)
- [Low stock](#low-stock)
- [Valuation](#valuation)
- [Integrity, concurrency and isolation](#integrity-concurrency-and-isolation)
- [ER diagram](#er-diagram)
- [API](#api)
- [Permissions](#permissions)
- [Screens](#screens)
- [Tests](#tests)

## Settings

Settings are columns on `shop_settings`. Change them at `PUT /api/v1/inventory/settings`, or with the inventory fields of the shop settings page.

| Setting | Column | Default | Notes |
|---|---|---|---|
| Inventory management | `inventory_enabled` | off | Turning it on creates a `MAIN` warehouse if the shop has none. |
| Allow negative stock | `allow_negative_stock` | off | Only allowed while inventory is on. |
| Low-stock alerts | `low_stock_alerts_enabled` | on | Writes an outbox event when a threshold is crossed. |
| Reserve on confirmation | `reserve_stock_on_confirmation` | on | Off: confirmation holds nothing, and stock is checked only when it is deducted. |
| Adjustment approval | `require_adjustment_approval` | on | Holds stock-reducing adjustments for approval. |
| Valuation method | `stock_valuation_method` | `weighted_average` | `fifo` or `weighted_average`. |
| Default warehouse | `default_warehouse_id` | – | Used by orders and returns. It must be active. |

Turning inventory **off** keeps all stock and history. While it is off:
- orders and returns move no stock and reservations are left as they are;
- stock-in, adjustments and transfers are refused with `inventory_disabled`;
- reading stock and history still works.

Turning it back on does **not** back-fill orders handled while it was off. An order picks up tracking at its next status change; see [Pending decisions](prompt-16-completion-report.md#pending-decisions).

## Warehouses

Each warehouse has:
- a code (unique per shop, stored in capitals), a name, an address (two lines, city, state, PIN) and a contact (name, phone, email);
- an active flag, and a mark for the shop's default.

Rules:
- The first warehouse of a shop becomes its default.
- The default warehouse cannot be deactivated (`default_warehouse_required`).
- A warehouse that still holds stock in any bucket cannot be deactivated (`warehouse_has_stock`).
- Warehouses are never deleted.

When an order or return needs the default warehouse and none is set, the first active warehouse is used. If there is no active warehouse, `MAIN` is reactivated or created. This happens inside the same transaction as the order or return.

## Stock model

One `inventory_stock` row per (shop, SKU, warehouse), with four buckets:

| Bucket | Meaning |
|---|---|
| `on_hand` | Sellable units physically held. |
| `reserved` | Part of on hand promised to confirmed orders. |
| `damaged` | Units kept apart as damaged; not sellable. |
| `defective` | Units kept apart as defective; not sellable. |

Derived figures, shown separately on every screen:
- **Available** = on hand − reserved;
- **Total** = on hand + damaged + defective.

A row is created at its first movement. The row also holds `minimum_quantity`, the low-stock threshold.

## Transaction types

Every bucket change is one `inventory_transactions` row. Each row stores:
- **what changed:** SKU, warehouse, bucket, the signed `quantity`, `previous_quantity` and `updated_quantity`;
- **cost:** `unit_cost`, where known;
- **what caused it:** type, reference (type, id, number), and links to the order, order item, fulfillment, sales return, transfer or adjustment;
- **when and who:** transaction date, remarks, created by and created at.

A database check enforces `updated = previous + quantity` and `quantity <> 0`.

| Type | Bucket(s) | Caused by |
|---|---|---|
| `opening_stock` | on hand + | Stock-in of opening balances |
| `stock_in` | on hand + | Goods received |
| `sales_out` | on hand − | Order deduction (completion or recorded fulfillment) |
| `customer_return` | on hand / damaged / defective + | Completed sales return |
| `supplier_return` | on hand − or defective − | Adjustment, or return disposition sent to the supplier |
| `stock_adjustment` | any except reserved | Physical count, increase or decrease |
| `warehouse_transfer` | on hand − at source, + at destination | Completed transfer |
| `damage` | on hand −, damaged/defective + | Marking stock damaged or defective |
| `correction` | on hand + | Restoring a deduction when a recorded fulfillment is cancelled |
| `reservation` | reserved + | Order confirmed |
| `reservation_release` | reserved − | Order fulfilled, cancelled, or its remainder closed |

The rows that belong to one operation share a `movement_id`.

## Order and fulfillment integration

`OrderInventoryService.SyncAsync(order)` runs inside the order's transaction after every status or fulfillment change. It runs from:
- submit, confirm, status change and cancel;
- recording, cancelling and closing fulfillments;
- approving bulk-order amendments.

It works out what each order line *should* have posted, compares it with what the ledger already holds for that order, and posts only the difference. Repeated or out-of-order calls are therefore safe. It is skipped entirely while inventory is off.

| Order state | Deducted (`sales_out`) | Reserved |
|---|---|---|
| Draft, pending confirmation | 0 | 0 |
| Confirmed, processing, ready | 0 for a normal order; fulfilled quantities for a bulk order | the quantity not yet deducted, if reservation is on |
| Completed (normal order) | full quantity | 0 |
| Bulk order, per recorded fulfillment | that fulfillment's **fulfilled** quantity | the rest, until it is fulfilled or closed |
| Remainder closed | unchanged | 0 |
| Cancelled | unchanged | 0 |

Details:
- **Partial fulfillment:** only the recorded fulfilled quantity is deducted. Planned quantities move nothing.
- **Cancelling a recorded fulfillment:** its deduction is put back with a `correction` row, and the quantity is reserved again if the order is still open.
- **Overselling:** when a confirmation, completion or fulfillment would take on hand or available stock below zero, it fails with `409 insufficient_stock`. The error details include the SKU, the warehouse and the available quantity it would have left, and the order is left unchanged. It goes through only when *Allow negative stock* is on.
- **Concurrency:** the order row is locked (`FOR UPDATE`) and stock rows are locked in a fixed order. Of two orders competing for the last units, exactly one succeeds (see the tests).

The warehouse is the shop's default warehouse. Orders do not pick a warehouse.

## Return integration

`InventoryReturnGateway` implements the existing `IReturnInventoryGateway` and replaces the deferred gateway from Prompt 15.

When a return is **completed**, its stock dispositions are posted to the default warehouse, linked to the return (`sales_return_id`, return number as reference):

| Disposition | Posting |
|---|---|
| `good` | on hand + (`customer_return`) |
| `damaged` | damaged + (`customer_return`) |
| `defective` | defective + (`customer_return`) |
| `supplier_return` | defective + (`customer_return`), then defective − (`supplier_return`) |

The two supplier-return rows keep the movement visible while leaving stock unchanged overall.

The return's `inventoryStatus` becomes `applied`, or `not_tracked` when inventory is off. Completing again never posts twice. Replacement orders are ordinary orders and follow the order rules above.

## Stock-in

`POST /inventory/stock-in` takes:
- a warehouse;
- a type, `stock_in` (default) or `opening_stock`;
- an optional date (not in the future), a bill or delivery note number, and remarks;
- one or more lines of SKU, quantity and **cost per unit**.

The cost is stored on the transaction as the valuation snapshot. It does not touch selling prices.

## Adjustments

| Type | Effect |
|---|---|
| `physical_count` | Sets the chosen bucket to the counted quantity. The difference is worked out when the adjustment is applied. |
| `increase` / `decrease` | Adds to or removes from on hand, damaged or defective. |
| `mark_damaged` / `mark_defective` | Moves on hand to damaged or defective (`damage`). |
| `supplier_return` | Removes on hand stock sent back to a supplier. |

Each adjustment is numbered `ADJ-000001` and requires a reason.

Approval:
- When *Adjustment approval* is on, every adjustment that reduces sellable stock waits in `pending_approval`. That is every type except `increase`, and a count below the current quantity.
- Pending adjustments move nothing.
- `inventory.adjustments.approve` approves them, or rejects them with a reason.
- The requester can cancel them.

Approval re-reads the current stock. A decrease that no longer fits fails with `insufficient_stock`.

Applied, rejected and cancelled adjustments are immutable (database trigger), so the full history is kept.

## Transfers

A transfer is numbered `TRF-000001`. It has a source and destination warehouse (which must differ and be active), a date, notes, and one or more SKU and quantity lines.

- With `completeNow` (the default), the source on hand stock is reduced and the destination increased in **one transaction**. It is refused with `insufficient_stock` when the source's *available* stock is short.
- Without `completeNow`, the transfer is saved as `pending` and moves nothing until it is completed. A pending transfer can be cancelled with a reason.
- Completed and cancelled transfers are immutable. Who created, completed or cancelled each one, and when, is kept.

## Low stock

- A threshold (`minimum_quantity`) is set per SKU and warehouse with `PUT /inventory/thresholds`. Setting it to `null` removes it.
- A row is **low** when available ≤ minimum.
- Low rows appear in `GET /inventory/low-stock` and on the dashboard.

**Alerts** are notification-ready, not sent:
- When a posting takes available from above the minimum to at or below it, and alerts are on, an `inventory.low_stock` row is written to `outbox_messages` in the same transaction.
- The row's payload holds the stock row, SKU, warehouse, available and minimum quantities.
- The alert is raised once per crossing; it is not repeated while the row stays low.

The worker delivers the event through the transactional outbox (leases, retries with back-off, dead letters; see [background-processing.md](background-processing.md)). `LowStockOutboxHandler` turns it into a `low_stock` notification for holders of `inventory.manage`. A daily `low-stock-check` job also summarises stock that stays low.

## Valuation

`GET /inventory/valuation?warehouseId=&asOf=` values **sellable (on hand) stock at cost**, using two methods side by side:
- **FIFO:** receipts form cost layers; issues consume the oldest layers first.
- **Weighted average:** each receipt re-averages the cost of the units held; issues go out at the current average.

`value` uses the shop's configured method. `totalFifoValue` and `totalWeightedAverageValue` are always both returned.

How the figures are worked out:
- Values are computed by replaying the on hand ledger in sequence up to `asOf`, per SKU and warehouse. Any past date can therefore be valued.
- Receipts carry their stock-in cost. A return or count increase with no cost is valued at the current average, or at the last known cost.
- A transfer moves its cost to the destination: the destination receives at the source's issue cost.
- Negative stock is valued at the current cost and corrected as receipts arrive.
- Damaged and defective units are not valued, and sales prices are never used.

## Integrity, concurrency and isolation

**Integrity and concurrency**
- **Single writer:** `InventoryLedger.PostAsync` is the only code that changes stock.
  - It locks the affected stock rows (`INSERT … ON CONFLICT DO NOTHING`, then `SELECT … FOR UPDATE` in SKU and warehouse order, so concurrent postings queue instead of deadlocking).
  - It applies the movements, appends one transaction per movement, and checks negative and oversold stock.
- **Database guards** (migration `AddInventoryManagement`):
  - `inventory_transactions` is append-only (no update, delete or truncate);
  - `inventory_stock` rows cannot be deleted or have their identity changed;
  - `inventory_stock_guard()` raises `insufficient_stock` when stock goes negative and the shop does not allow it;
  - deferred constraint triggers (`inventory_stock_matches_ledger()`) check **at commit** that every stock row equals the sum of its transactions. A direct `UPDATE inventory_stock` therefore fails with `inventory_ledger_mismatch`;
  - `inventory_documents_protect()` makes decided adjustments and transfers immutable.

**Isolation**
- All inventory tables carry `tenant_id` and `shop_id`, with EF query filters and **forced RLS** on `current_tenant_id()`.
- Warehouse and SKU foreign keys are composite with the tenant (and shop), so another tenant's warehouse or SKU cannot be referenced.
- `outbox_messages` has RLS enabled but not forced. The worker, which runs without a tenant context, claims and completes messages only through the SECURITY DEFINER functions `outbox_claim`, `outbox_complete` and `outbox_fail` (Prompt 18 versions).

## ER diagram

```mermaid
erDiagram
  shops ||--|| shop_settings : has
  shop_settings }o--o| warehouses : "default warehouse"
  shops ||--o{ warehouses : owns
  warehouses ||--o{ inventory_stock : holds
  product_skus ||--o{ inventory_stock : "stocked as"
  inventory_stock ||--o{ inventory_transactions : "changed by"
  orders ||--o{ inventory_transactions : "reserves / deducts"
  order_fulfillments ||--o{ inventory_transactions : "deducts"
  sales_returns ||--o{ inventory_transactions : "restocks"
  inventory_adjustments ||--o{ inventory_transactions : "applies"
  warehouse_transfers ||--o{ inventory_transactions : "moves"
  warehouse_transfers ||--|{ warehouse_transfer_items : lines
  warehouses ||--o{ inventory_adjustments : in
  warehouses ||--o{ warehouse_transfers : "from / to"
  tenants ||--o{ outbox_messages : events

  inventory_stock {
    uuid inventory_stock_id PK
    uuid tenant_id
    uuid shop_id
    uuid product_sku_id FK
    uuid warehouse_id FK
    numeric on_hand_quantity
    numeric reserved_quantity
    numeric damaged_quantity
    numeric defective_quantity
    numeric minimum_quantity
  }
  inventory_transactions {
    uuid inventory_transaction_id PK
    bigint sequence_number
    uuid inventory_stock_id FK
    varchar transaction_type
    varchar stock_bucket
    numeric quantity
    numeric previous_quantity
    numeric updated_quantity
    numeric unit_cost
    uuid movement_id
    varchar reference_type
    varchar reference_number
    date transaction_date
    uuid created_by_user_id
  }
  outbox_messages {
    uuid outbox_message_id PK
    varchar event_type
    jsonb payload
    timestamptz processed_at
    int attempts
  }
```

## API

All routes are under `/api/v1`.

| Method and route | Permission | Purpose |
|---|---|---|
| `GET /inventory/settings` | view, manage or `shop_settings.manage` | Read settings |
| `PUT /inventory/settings` | manage or `shop_settings.manage` | Enable/disable, rules, default warehouse, method |
| `GET /warehouses?includeInactive=` | view or manage | List warehouses |
| `GET /warehouses/{id}` | view or manage | One warehouse |
| `POST /warehouses` · `PUT /warehouses/{id}` | manage | Create, edit |
| `POST /warehouses/{id}/activate` · `/deactivate` | manage | Activate, deactivate |
| `GET /inventory/dashboard` | view | Totals, low stock, pending work, recent movements |
| `GET /inventory/stock?warehouseId=&productSkuId=&search=&lowStockOnly=&inStockOnly=` | view | Stock rows |
| `GET /inventory/stock/skus/{skuId}` | view | One SKU, totals plus per warehouse |
| `GET /inventory/warehouses/{id}/stock` | view | Warehouse-wise stock |
| `POST /inventory/stock-in` | `inventory.stock_in` | Opening stock or goods received |
| `PUT /inventory/thresholds` | manage | Minimum levels |
| `GET /inventory/low-stock?warehouseId=` | view | Low-stock report |
| `GET /inventory/transactions?…` | view | History (type, SKU, warehouse, order, return, dates) |
| `GET /inventory/valuation?warehouseId=&asOf=` | `inventory.valuation.view` | Valuation report |
| `GET/POST /inventory/adjustments` · `GET /inventory/adjustments/{id}` | view / `inventory.adjust` | List, create, read |
| `POST /inventory/adjustments/{id}/approve` · `/reject` | `inventory.adjustments.approve` | Decide; rejecting needs remarks |
| `POST /inventory/adjustments/{id}/cancel` | `inventory.adjust` | Withdraw a pending adjustment |
| `GET/POST /inventory/transfers` · `GET /inventory/transfers/{id}` | view / `inventory.transfer` | List, create, read |
| `POST /inventory/transfers/{id}/complete` · `/cancel` | `inventory.transfer` | Complete, or cancel with a reason |

Error codes (all `409` unless noted):

| Code | Meaning |
|---|---|
| `inventory_disabled` | The operation needs inventory to be on. |
| `insufficient_stock` | The operation would take stock below zero. |
| `warehouse_inactive` | The warehouse is not active. |
| `warehouse_has_stock` | The warehouse still holds stock. |
| `default_warehouse_required` | The default warehouse cannot be deactivated. |
| `adjustment_not_pending` | The adjustment has already been decided. |
| `transfer_not_pending` | The transfer is no longer pending. |
| `inventory_immutable` | A decided record cannot be changed. |
| `inventory_ledger_mismatch` | Raised by the database at commit when stock does not equal its ledger. |

Duplicate warehouse codes also return `409`; validation errors return `400`.

## Permissions

New codes, seeded by migration `AddInventoryManagement` (`inventory.view` and `inventory.manage` already existed):

| Permission | SaaS Admin | Owner | Manager | Cashier | Sales Staff | Inventory Manager |
|---|---|---|---|---|---|---|
| `inventory.view` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `inventory.manage` | ✓ | ✓ | ✓ | – | – | ✓ |
| `inventory.stock_in` | ✓ | ✓ | ✓ | – | – | ✓ |
| `inventory.adjust` | ✓ | ✓ | ✓ | – | – | ✓ |
| `inventory.adjustments.approve` | ✓ | ✓ | ✓ | – | – | – |
| `inventory.transfer` | ✓ | ✓ | ✓ | – | – | ✓ |
| `inventory.valuation.view` | ✓ | ✓ | ✓ | – | – | ✓ |

Services check codes only, never role names.

## Screens

Angular, `frontend/src/app/features/inventory/`, under **Inventory → Stock** in the side navigation. Each route is guarded by permission, and the tab bar shows only what the user may open.

| Route | Screen |
|---|---|
| `/inventory` | Dashboard: available, reserved, damaged, defective and total; low-stock items; pending approvals and transfers; recent movements. Explains when inventory is off. |
| `/inventory/stock` | Stock overview with search, warehouse and low-stock filters; a SKU panel with the per-warehouse breakdown and editable minimum levels. |
| `/inventory/stock-in` | Multi-line stock-in with cost per unit and running value. |
| `/inventory/adjustments` | New adjustment with a live preview (current, change, result, and whether approval is needed); approval queue with approve, reject and cancel. |
| `/inventory/transfers` | New transfer (move now or leave pending); history with complete and cancel. |
| `/inventory/history` | Ledger with before, change, after, cost, reference and user; filters by type, warehouse and date; links to orders and returns. |
| `/inventory/low-stock` | Low-stock report with the shortfall. |
| `/inventory/valuation` | FIFO and weighted-average valuation by warehouse and as-of date. |
| `/inventory/warehouses` | Warehouses: create, edit, activate and deactivate. |
| `/inventory/settings` | Inventory settings. |

## Tests

**Backend.** `InventoryApiTests` (9 tests) runs through the real HTTP pipeline against PostgreSQL with RLS, as the non-bypass application role. It covers:
- inventory on and off;
- stock-in and stock-out;
- reservation, overselling and negative stock;
- partial bulk fulfillment, and the restore when a fulfillment is cancelled;
- release on cancellation and on closing the remainder;
- return dispositions;
- transfers and adjustments with approval;
- permissions;
- concurrent confirmations and receipts;
- low stock and outbox dispatch;
- FIFO and weighted-average valuation, including transfers and as-of dates;
- tenant isolation, RLS and immutability.

**Frontend.** `inventory.spec.ts` covers quantity rules, the adjustment preview and approval rules, line validation, labels, every service route, the dashboard figures and the stock-in validation.
