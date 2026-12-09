# Normal Order Management

Orders are scoped to the authenticated tenant and selected shop. The module supports manually created collection and delivery orders, exact SKU selection, customer pricing, one-time price adjustments, GST, confirmation, status history, and cancellation. It does not implement inventory reservations or returns. Bulk orders and partial fulfillment build on this module; invoices and payments are described in [invoices-payments.md](invoices-payments.md).

## Order creation and pricing

1. Select an existing customer in the active shop, or provide a new customer profile in the create request. A customer must be active and linked to the shop.
2. Select each exact SKU. The API accepts SKU IDs only; it does not infer a SKU from an ambiguous product name.
3. Enter a positive quantity that conforms to the SKU's packaging rules. Each SKU appears once per order.
4. The order service resolves each unit price through `PricingEngineService`, which applies customer-specific, customer-type, assigned price-list, and default-list rules.
5. A line may have a one-time unit-price override or manual discount, but not both. Both require a reason and `pricing.override` permission. Adjustments belong only to that order.
6. `GstCalculationService` calculates each line using the shop's GST setting, effective product/SKU configuration, and place of supply. Line and order totals are rounded to two decimal places.
7. New orders start as drafts. Submitting moves the order to `pending_confirmation` when shop settings require owner confirmation; otherwise it recalculates and confirms immediately.

Draft updates recalculate prices and tax. Confirmation recalculates before recording confirmation. With `priceLockMode=at_confirmation`, the agreed price and tax calculation are then locked. With `priceLockMode=at_fulfillment`, the order recalculates and locks at the fulfillment milestone (collection ready or delivery processing). Locked/confirmed orders cannot be edited through draft endpoints.

Order item records preserve product, SKU, variant, packaging, unit, resolved-price JSON, and GST calculation JSON snapshots, alongside explicit quantities and monetary totals. Later changes to catalogue, price lists, or GST configuration therefore do not rewrite stored order snapshots. Snapshot JSON is captured at recalculation/confirmation; changing draft details replaces the draft's prior item snapshots.

Order numbers use a per-shop atomic PostgreSQL upsert on `order_number_sequences`; no `MAX()+1` allocation is used. The prefix is configurable through shop settings (`orders.orderNumberPrefix`, default `ORD-`). Numbers are unique within each shop. A rolled-back transaction may leave a gap.

## Status workflow

```mermaid
stateDiagram-v2
    [*] --> draft
    draft --> pending_confirmation: submit (confirmation required)
    draft --> confirmed: submit (confirmation not required)
    pending_confirmation --> confirmed: authorized confirmation
    pending_confirmation --> cancelled: reject with reason
    draft --> cancelled: cancel with reason
    confirmed --> processing
    confirmed --> cancelled: cancel with reason
    processing --> ready_for_collection: collection
    processing --> completed: delivery
    processing --> cancelled: cancel with reason
    ready_for_collection --> completed
    ready_for_collection --> cancelled: cancel with reason
    completed --> [*]
    cancelled --> [*]
```

Every transition records the acting user, timestamp, prior/new status, and optional remark in `order_status_history`. Rejections and cancellations require a reason. Completed and cancelled orders are terminal. Status transitions are checked by the service and constrained to known status codes in the database.

## API

All routes require authentication and use tenant/shop scope from the active session; clients cannot choose a tenant ID.

The cashier role receives the read permissions needed to select customers, inspect exact SKUs, resolve customer prices, and enter an order. Existing catalogue/pricing/customer mutation permissions remain separately guarded; order adjustments still require `pricing.override`, confirmation requires `orders.confirm`, and cancellation requires `orders.cancel`.

| Method and route | Permission | Purpose |
|---|---|---|
| `POST /api/v1/orders` | `orders.create`, `pricing.view` | Create a draft with customer and exact SKU lines |
| `GET /api/v1/orders` | `orders.view` | Paginated list; filter by order number, customer, date range, status, payment status |
| `GET /api/v1/orders/{orderId}` | `orders.view` | Read order, adjustments, notes, and item snapshots |
| `PUT /api/v1/orders/{orderId}` | `orders.update`, `pricing.view` | Replace a draft's customer, fulfillment details, note, and lines |
| `POST /api/v1/orders/{orderId}/items` | `orders.update`, `pricing.view` | Add a line to a draft |
| `PUT /api/v1/orders/{orderId}/items/{itemId}` | `orders.update`, `pricing.view` | Update a draft line |
| `DELETE /api/v1/orders/{orderId}/items/{itemId}` | `orders.update`, `pricing.view` | Remove a draft line |
| `POST /api/v1/orders/{orderId}/submit` | `orders.update`, `pricing.view` | Submit for confirmation, or confirm immediately per shop settings |
| `POST /api/v1/orders/{orderId}/confirm` | `orders.confirm`, `pricing.view` | Recalculate and confirm a pending order |
| `POST /api/v1/orders/{orderId}/reject` | `orders.confirm` | Reject a pending order; requires a reason |
| `PUT /api/v1/orders/{orderId}/status/{status}` | `orders.update`, `pricing.view` | Advance through an allowed operational status |
| `POST /api/v1/orders/{orderId}/cancel` | `orders.cancel` | Cancel with a required reason |
| `GET /api/v1/orders/{orderId}/status-history` | `orders.view` | Read status audit trail |
| `GET /api/v1/orders/{orderId}/transitions` | `orders.view` | Get currently allowed next statuses |

Requests with a price override or manual discount additionally require `pricing.override`. The APIs return the shared validation/problem response format for invalid input, permissions, missing resources, or invalid status changes.

## Database and ER diagram

Migration `20261207121815_AddOrderManagement` creates order, item, note, adjustment, status-history, and per-shop number-sequence tables. `20261207123058_AddOrderWorkflowConstraints` adds status-history checks and associated permission seeding. Tenant-owned order tables have forced RLS. Composite foreign keys bind orders to their shop/customer mapping, items to their order and SKU, and child records to their order.

```mermaid
erDiagram
    TENANTS ||--o{ ORDERS : owns
    SHOPS ||--o{ ORDERS : receives
    CUSTOMERS ||--o{ ORDERS : places
    ORDERS ||--|{ ORDER_ITEMS : contains
    ORDERS ||--o{ ORDER_NOTES : records
    ORDERS ||--o{ ORDER_STATUS_HISTORY : tracks
    ORDERS ||--o{ ORDER_PRICE_ADJUSTMENTS : adjusts
    ORDER_ITEMS ||--o{ ORDER_PRICE_ADJUSTMENTS : targets
    PRODUCT_SKUS ||--o{ ORDER_ITEMS : snapshots
    SHOPS ||--o| ORDER_NUMBER_SEQUENCES : numbers
```

Amounts use `numeric(18,2)`, quantities use `numeric(18,4)`, and timestamps are UTC `timestamptz`. `orders` stores shop/customer, status, fulfillment, place of supply, totals, payment-status placeholder, actors, cancellation reason, and lifecycle timestamps. `order_items` stores the exact SKU and descriptive snapshots, price/discount/tax totals, and JSONB price/GST snapshots. Status history, notes, and adjustments are separate child tables. The order prefix is an addition to existing `shop_settings`; no duplicate shop-settings table is introduced.

## Invoices and payment status

Confirmed orders with locked prices are invoiced from the order (normal orders in full, bulk orders by fulfilled quantity); the invoice copies the order's price and GST snapshots and never changes the order's amounts. Once an issued invoice exists, `POST /orders/{id}/cancel` returns `409 order_has_invoice` (cancel the invoice first), and an invoiced fulfillment cannot be cancelled (`409 fulfillment_invoiced`). `orders.payment_status` is maintained from the order's invoices: `unpaid`, `partially_paid`, or `paid` once everything billable is invoiced and nothing is outstanding. See [invoices-payments.md](invoices-payments.md).

## Replacement orders (Prompt 15)

A settled sales return can create a replacement order. It is an ordinary **draft order** for the same customer, created with `OrderService.CreateDraftAsync` and priced with current prices and GST, and it is linked through `replacement_orders`. The return value applied to it is issued as customer credit. Any price difference is paid on the replacement invoice. The order then follows the normal workflow (confirm, fulfil, invoice). See [sales-returns.md](sales-returns.md#settlement-resolution).

## Inventory

Since Prompt 16, orders are integrated with the optional inventory module. When the shop's inventory is **off**, orders work without stock checks, as before. When it is **on**, every status and fulfillment change syncs the order's stock inside the same transaction:
- drafts hold nothing;
- confirmation reserves the ordered quantity (if *Reserve on confirmation* is on);
- completing a normal order deducts it;
- recording a bulk fulfillment deducts only the fulfilled quantity;
- cancelling releases the reservation;
- cancelling a recorded fulfillment restores its deduction.

Overselling fails with `409 insufficient_stock` unless the shop allows negative stock. See [inventory.md](inventory.md#order-and-fulfillment-integration).

## Test coverage

`OrderManagementApiTests` exercises the HTTP pipeline with PostgreSQL/RLS, customer-specific shop scope, pricing resolution, inclusive GST snapshots, draft submission/confirmation, price locking, edit rejection, status history, and cross-tenant order isolation. Run with:

```powershell
dotnet test backend/tests/Vyapar.Infrastructure.IntegrationTests/Vyapar.Infrastructure.IntegrationTests.csproj
```
