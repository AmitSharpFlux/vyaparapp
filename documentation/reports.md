# Dashboard and Business Reports

The dashboard and 42 reports read the transactional tables directly. There are no summary tables, so the figures cannot drift from invoices, payments, orders, returns or stock. Reports are read-only. Every query names the tenant and shop explicitly, and PostgreSQL row-level security still limits each connection to the current tenant.

- Engine: `Vyapar.Infrastructure/Reporting/ReportEngine*.cs`. It is shared by the API and the background worker.
- API: `Vyapar.Api/Modules/Reports`, which handles validation, permissions, date presets, caching and exports.
- UI: `frontend/src/app/features/dashboard` (the overview) and `frontend/src/app/features/reports` (catalogue, report viewer and exports).

## Calculation definitions

| Term | Definition |
|---|---|
| **Sales** | Issued invoices (status `issued`) dated in the period, by `invoice_date`. Draft and cancelled invoices never count. Orders are not sales: an order becomes a sale only when it is invoiced. |
| **Sales amount** | The invoice grand total, including GST, charges and round-off. Gross, discount, taxable value, CGST, SGST, IGST and total GST are always shown as separate columns. |
| **Line-based sales** (product, SKU, category, customer and customer type) | Built from invoice lines. Their "final amount" is the sum of line totals, so it excludes invoice-level charges and round-off. Each of these reports carries a note saying so. |
| **Sales trend** (dashboard) | One point per day (ranges up to 62 days) or per month, with zero for periods without sales. A range longer than 36 months (the `all` preset) starts at the first sale. |
| **Net sales** (dashboard) | Sales minus credit notes dated in the period. |
| **Payments received** | Recorded payments (status `recorded`) by `payment_date`. Payments are never inferred from invoice totals. Reversed payments are excluded unless the payment-history report is filtered to `reversed`. Customer-credit applications are shown separately and are not counted as money received. |
| **Allocated / unallocated** | Taken from payment allocation records. |
| **Invoice payment status** | `paid`, `partially_paid`, `unpaid`, or `overdue`. Overdue means unpaid or partly paid with a due date before the shop's today. It is computed in SQL with the same rule as `InvoiceMath.EffectivePaymentStatus`. `open` means any outstanding amount. |
| **Outstanding / overdue** (dashboard) | The current position across all open issued invoices, whatever period is selected. |
| **Customer outstanding** | Uses the same query as the billing outstanding screen (`CustomerBalanceQuery`). Net balance = outstanding − advance − customer credit. |
| **Orders** | Orders created in the period (by `created_at`, an instant), grouped by status. The total excludes drafts. Order value excludes drafts and cancelled orders. |
| **Pending bulk quantity** | Open bulk orders only: ordered quantity minus the quantity fulfilled by non-cancelled fulfillments. Each fulfillment is counted once, so partial deliveries are never double counted. |
| **Pending fulfillments** | Fulfillments with status `pending`, `scheduled` or `in_progress` on orders that are not completed or cancelled. |
| **Fulfillment history** | Planned, fulfilled and shortfall per fulfillment, dated by fulfilled date (or scheduled date when not yet fulfilled). |
| **Customers** | Customers linked to the shop. **New** = linked during the period. **Active** = at least one issued invoice in the period. |
| **Returns** | Accepted returns (`approved` or `completed`) by return date. Refunds are dated by refund date. Credit notes are dated by credit-note date. Credit issued comes from the customer credit ledger. |
| **Inventory** | Current stock buckets. Available = on hand − reserved. Total = on hand + damaged + defective. Valuation replays the stock ledger with `StockValuation.Replay`, the same code the inventory valuation screen uses, as of the end date. It uses the shop's method (FIFO or weighted average). Damaged and defective stock is not valued. |

**Cancelled records** (invoices, orders, payments, returns) are excluded from every sum. The only exceptions are reports filtered explicitly to a cancelled or reversed status.

**Time zones.** Periods are the shop's calendar dates, using the time zone from shop settings, with UTC as the fallback. A local range [From, To] covers the instants from the start of From up to (but not including) the start of To + 1 day in that zone. This means date columns (invoice, payment and return dates) and timestamp columns (order creation, customer joining) agree. "Today" is also the shop's date.

## Reports

| Area | Key | What it shows |
|---|---|---|
| Sales | `sales.period` | Per day, week, month or year (`groupBy`): invoices, quantity, gross, discount, taxable, CGST/SGST/IGST, GST, charges and final amount |
| | `sales.product`, `sales.sku`, `sales.category`, `sales.customer`, `sales.customer_type` | Line-based sales by dimension |
| | `sales.payment_method` | Payments by method, with allocated and unallocated amounts |
| Orders | `orders.status` | Orders, bulk orders and value per status |
| | `orders.list` | Orders with status filter (pending confirmation, processing, completed, cancelled…), bulk-only flag and invoiced amount |
| | `orders.bulk_pending` | Open bulk-order lines with ordered, fulfilled and pending quantity |
| | `orders.fulfillments` | Partial fulfillment history |
| | `orders.customers` | Customer-wise order history |
| Payments | `payments.methods` | Collections by cash, UPI, bank transfer, card… |
| | `payments.history` | Payment collection history |
| | `payments.invoices` | Paid, partially paid, unpaid, overdue or open invoices |
| | `payments.outstanding` | Customer outstanding today |
| Customers | `customers.list` | Customers with segment filter (new, active, inactive) |
| | `customers.top` | Top customers by sales |
| | `customers.purchase_history` | One customer's invoices (`customerId` required) |
| | `customers.outstanding`, `customers.credit` | Outstanding and credit balances |
| Products | `products.best_sellers`, `products.best_skus`, `products.low_sellers` | Ranked by quantity; low sellers include products with no sales |
| | `products.quantity`, `products.category` | Product-wise quantity and category sales |
| | `products.price_history` | Price changes on the shop's price lists |
| Inventory | `inventory.stock`, `inventory.warehouses`, `inventory.low_stock`, `inventory.damaged` | Current stock positions |
| | `inventory.movements`, `inventory.adjustments` | Stock ledger and adjustment history |
| | `inventory.valuation` | FIFO and weighted-average value |
| Returns | `returns.status`, `returns.product`, `returns.customer`, `returns.reasons` | Return counts, quantities and values |
| | `returns.refunds`, `returns.credits`, `returns.replacements`, `returns.credit_notes` | Settlement detail |

Inventory reports are hidden from the catalogue, and return `409 inventory_disabled`, when the shop does not track inventory.

## API

All endpoints are under `/api/v1` and need an authenticated user with a resolved tenant and shop.

| Method and path | Purpose | Permission |
|---|---|---|
| `GET /dashboard?preset=&from=&to=&shopId=` | Dashboard figures. Sections the caller may not see are `null`. | `dashboard.access`, with each section following its view permission |
| `GET /reports?shopId=` | Catalogue of reports the caller may open, with filters, columns and chart hints | `reports.access` |
| `GET /reports/{key}?…` | One page of a report, with totals over all matching rows | `reports.access` plus the data's view permission |
| `GET /reports/{key}/export?format=csv\|xlsx\|pdf&…` | `200` with the file, or `202` with a queued export | the above plus `reports.export` |
| `GET /reports/exports` | The caller's own exports (paged) | `reports.export` |
| `GET /reports/exports/{id}` | One export's status | `reports.export` (requester only) |
| `GET /reports/exports/{id}/download` | The finished file (`409 export_not_ready` until done) | `reports.export` (requester only) |

**Query parameters**

| Parameter | Values |
|---|---|
| `preset` | `today`, `yesterday`, `last_7_days`, `last_30_days`, `this_month`, `previous_month`, `all`, `custom` (with `from`/`to`). Without a preset, the report's default range applies. |
| Entity filters | `customerId`, `customerTypeId`, `productId`, `productSkuId`, `categoryId`, `warehouseId` |
| Shape and paging | `status`, `groupBy` (`day`, `week`, `month`, `year`), `segment`, `bulkOnly`, `sort`, `descending`, `page`, `pageSize` (1–500) |
| `shopId` | Another active shop of the same business |

A filter that a report does not list in its catalogue entry is ignored. Sorting accepts only the report's sortable columns; anything else falls back to the default sort.

**Report permissions.** Every report needs `reports.access` plus the view permissions of the data it shows:

| Reports | Also needs |
|---|---|
| Sales and products | `invoices.view` |
| Orders | `orders.view` |
| Payment methods and history | `payments.view` |
| Invoice status and outstanding | `invoices.view` |
| Customers | `customers.view`, plus `invoices.view` for the sales-based reports, or `customer_credit.view` for credit |
| Price history | `pricing.history.view` |
| Inventory | `inventory.view`, plus `inventory.valuation.view` for valuation |
| Returns | `returns.view` |

**Role mapping.**
- The new `reports.export` permission is seeded for the SaaS admin, shop owner, shop manager and inventory manager.
- Cashiers and sales staff keep `dashboard.access` but have no `reports.access`.
- The inventory manager sees only inventory reports.

## Export workflow

1. The API runs the report with the on-screen filters and sort, and all rows.
   - Up to `Reports:SyncExportRows` rows (default 5,000), the file is built during the request and returned.
2. Above that threshold, the API saves a `report_exports` row (status `queued`) with the resolved query as JSON, plus a `reports.export_requested` outbox message, in the same transaction. It answers `202`.
3. The worker's `ReportExportOutboxHandler` does the build:
   - it opens a scope bound to the export's tenant, shop and requesting user, so query filters and RLS apply exactly as in the API;
   - `ReportExportProcessor` marks the row `processing`, runs the report, renders the file and stores it at `private/tenants/{tenant}/shops/{shop}/reports/{exportId}/{file}`;
   - it then marks the row `completed` (or `failed` with a safe message). The stored query is always re-scoped to the export's own tenant and shop.
4. The requester polls `GET /reports/exports/{id}` (the UI refreshes "My exports" every 5 seconds while anything is pending) and downloads the file. Other users get `404`.
5. When the export completes or fails, the requester also gets a `report_ready` notification (Prompt 18).
6. After `Worker:Retention:ReportExportDays` (7 by default) the `temp-file-cleanup` job deletes the file and marks the export `expired`; request it again to rebuild it. See [background-processing.md](background-processing.md).

**Formats.**
- **CSV:** UTF-8 with BOM.
- **Excel:** text cells, never formulas.
- **PDF:** A4 landscape with repeating headers and page numbers, built with QuestPDF (it needs `InvoicePdf:QuestPdfLicense`).
- Every format carries the same rows and a totals row.

**Limits.**
- 100,000 rows for CSV and Excel; 10,000 for PDF.
- Larger requests are refused with `409 export_too_large` before any work starts.
- Re-delivered outbox messages are harmless, because completed or failed exports are skipped.

## Caching

Only the dashboard is cached. It is held for 5 minutes in the distributed cache (Redis).

**Cache key.** The key is:

`reports:dashboard:{tenant}:{shop}:{generation}:{from}:{to}:{today}:{sections}`

- The tenant and shop lead the key, so entries can never be shared across businesses or shops.
- `sections` encodes the caller's permitted sections, so users with fewer permissions never receive data cached for someone who can see more.

**Generation and invalidation.** The generation is a random token per tenant and shop, stored at `reports:version:{tenant}:{shop}`.
- `ReportCacheInvalidationInterceptor` is a SaveChanges and transaction interceptor. It collects the tenant and shop of every changed row.
  - Tenant-level rows, such as customers and products, count against the current shop.
  - Report exports and outbox rows are ignored.
- It moves the generation on only **after the transaction commits**, or straight away when there is no transaction. A reader therefore cannot cache pre-commit data under the new generation.
- Old entries become unreachable and expire on their own.

If Redis is down, `RedisCacheService` swallows the error and every request is computed fresh.

## Indexing

The migration `20261208110341_AddReportingModule` adds these indexes, all leading with `(tenant_id, shop_id, …)`:

| Table | Index on | Used by |
|---|---|---|
| `invoice_items` | `product_sku_id`, `product_id` | Product, SKU and low-seller reports |
| `orders` | `created_at` | Order reports by period |
| `order_fulfillments` | `status` | Pending fulfillments |
| `sales_return_items` | `product_sku_id` | Returns by product |
| `credit_notes` | `credit_note_date` | Credit notes and net sales |
| `refund_transactions` | `refund_date` | Refunds |
| `customer_credit_transactions` | `created_at` | Credit issued |
| `customer_shop_mappings` | `created_at` | New customers |

Existing indexes already cover invoices by date, customer and payment status; payments by date and customer; returns by status and date; and the inventory tables.

Report queries aggregate in SQL. Totals use the same filtered query, and are computed in memory only when every row is already on the page. Each run is capped at 100,000 rows. Only period sales (one SQL group per day, rolled up into weeks, months or years) and valuation (a ledger replay) finish in memory.

## Tests

`ReportsApiTests` (7 tests) covers:
- dashboard figures against known invoices, payments, cancellations and a settled return;
- every report run and sorted by each of its columns;
- date presets, custom ranges and the shop time zone;
- overdue status;
- role-based visibility and tenant isolation;
- the inventory-disabled state;
- CSV, Excel and PDF exports and their totals;
- background exports through the real outbox handler, including requester-only access;
- cache isolation and invalidation on commit;
- bulk and partial fulfillment without double counting.

The test host replaces Redis with an in-memory distributed cache and sets `Reports:SyncExportRows` to 3, so the background path runs with small data.
