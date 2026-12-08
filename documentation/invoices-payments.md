# Invoices and Payments

Invoices are issued from confirmed orders. Payments are recorded against them. Both are scoped to the active tenant and shop. Neither changes the order's prices, discounts or GST: every invoice amount is copied from the order's locked snapshot, or calculated with the same `GstCalculator` from the fulfillment snapshot.

Financial records are never edited or deleted. A mistake is corrected by cancelling an invoice or reversing a payment, and that correction is itself recorded.

## Invoice workflow

### What can be invoiced

| Order | Invoice type | What is billed |
|---|---|---|
| Normal order | `full_order` | Every order line, exactly as confirmed. One active invoice per order. |
| Bulk order | `fulfillment` | Recorded **fulfilled** quantities from `completed` or `partially_completed` fulfillments that are not yet invoiced. Several invoices per order. |

An order can be invoiced only when both conditions hold:
- its status is `confirmed`, `processing`, `ready_for_collection` or `completed`;
- its prices are locked (`orders.prices_locked_at` is set).

With `priceLockMode=at_fulfillment`, a normal order becomes invoiceable at its fulfillment milestone. Bulk orders always lock at confirmation.

### Steps

1. The **Generate invoice** screen (`/invoices/generate/{orderId}`) calls `GET /api/v1/orders/{id}/invoiceable`. The response holds:
   - what can be billed now;
   - quantities already invoiced;
   - any existing invoices;
   - a `blockedCode` and `blockedReason` when nothing can be invoiced.
2. For bulk orders, the user picks which fulfillments to bill. Leaving out `fulfillmentIds` bills everything uninvoiced.
3. The user sets:
   - the invoice date (today or earlier, not before the order date);
   - payment terms: 0–365 days. The default is the customer's credit days when credit is enabled, otherwise the shop's `defaultPaymentTermsDays`;
   - notes and terms;
   - optional post-tax adjustments, up to 10:
     - `charge`, such as delivery;
     - `discount`, which needs `pricing.override` and cannot exceed the total;
     - optional round-off to the nearest rupee.
4. `POST /api/v1/orders/{id}/invoices` (normal) or `POST /api/v1/bulk-orders/{id}/invoices` (bulk) runs these steps in one transaction:
   - locks the order row (`SELECT … FOR UPDATE`);
   - re-checks invoiced quantities;
   - draws the invoice number;
   - copies the snapshots;
   - writes the status history;
   - updates the order's `payment_status`.

### Never billing twice

Three layers prevent a quantity from being billed twice:
- **Order row lock.** Concurrent requests for the same order are serialised. The second request sees what the first issued and gets `409 nothing_to_invoice` (bulk) or `409 order_already_invoiced` (normal).
- **Partial unique index.** `ux_invoices_one_issued_full_order` allows one issued `full_order` invoice per order.
- **Database trigger.** `invoice_items_check_quantity` raises `invoice_quantity_exceeded`, mapped to 409, if issued invoice lines would exceed the ordered quantity or a fulfillment line's recorded quantity.

### Effects on orders

- An order with an issued invoice cannot be cancelled: `409 order_has_invoice`. Cancel the invoice first.
- A fulfillment that has been invoiced cannot be cancelled: `409 fulfillment_invoiced`.
- `orders.payment_status` follows the invoices. It becomes `paid` only when everything billable is invoiced and nothing is outstanding. For a bulk order whose remainder is closed, billable means the fulfilled quantity. The order's own amounts are never changed.

### Snapshots

Each invoice stores JSON snapshots of the seller and the customer. The seller snapshot holds the display and legal name, address, GSTIN, PAN, phone, email and logo key. The customer snapshot holds the name, company, billing address, GSTIN, mobile, email and code. The invoice also keeps the delivery address, order number, place of supply, and the terms, footer and payment-instruction texts as they were at issue.

Each invoice line stores:
- product, SKU, variant, packaging and unit names;
- HSN/SAC code and GST rate;
- price mode;
- base and unit price;
- discount, taxable value, CGST, SGST and IGST, tax, and final amount;
- the price and GST snapshot JSON.

Later changes to customers, products, price lists, GST rates or shop details do not change an issued invoice. This is covered by integration tests.

### Cancellation

`POST /api/v1/invoices/{id}/cancel` requires `invoices.cancel` and a reason. Payments must be reversed first; otherwise the API returns `409 invoice_has_payments`. A cancelled invoice:
- keeps its number, which is never reused;
- has its outstanding amount set to 0;
- gets a status-history row.

The order can then be invoiced again under the next number.

## Invoice numbering

Numbers are built as `prefix + sequence + separator + suffix`. The default is `INV-` + sequence + `-` + the financial-year start year, so for FY 2026-27 the numbers are `INV-1-26`, `INV-2-26` and so on.

| Setting (`invoice_number_settings`) | Values | Default |
|---|---|---|
| `prefix` | Up to 20 letters, digits, `/`, `_`, `-`, stored upper case | `ShopDefaults:InvoicePrefix` (`INV-`) |
| `minimum_digits` | 0–10; zero-pads the sequence (`5` gives `00042`) | 0 |
| `suffix_mode` | `fy_start_yy` (26), `fy_end_yy` (27), `fy_full` (2026-27), `custom`, `none` | `fy_start_yy` |
| `custom_suffix` | Up to 20 characters, used with `custom` | — |
| `suffix_separator` | `-`, `/`, `_` or empty | `-` |
| `financial_year_start_month` | 1–12 | 4 (April) |
| `reset_every_financial_year` | Restart at `starting_number` each financial year | true |
| `starting_number` | First number of a new sequence | 1 |

**Financial-year transition.** The financial year comes from the invoice date and the start month. With the defaults, 31 Mar 2027 is still FY 2026-27 and 1 Apr 2027 starts 2027-28. When numbering resets every year, the sequence period is the FY label, and the first invoice of a new year gets `starting_number` automatically. Numbers that reset yearly must have a financial-year suffix (`fy_start_yy`, `fy_end_yy` or `fy_full`); otherwise the same number would repeat, and the API rejects that combination.

**Concurrency.** Numbers are never computed as `MAX()+1`. Each number comes from one atomic upsert on `document_number_sequences (tenant_id, shop_id, document_type, period_key)`:

```sql
INSERT … VALUES (…, @startingNumber)
ON CONFLICT (tenant_id, shop_id, document_type, period_key)
DO UPDATE SET last_value = document_number_sequences.last_value + 1
RETURNING last_value;
```

The row lock serialises concurrent issuers, so each gets a distinct number. The increment is part of the issuing transaction: a failed issue rolls it back, which avoids gaps. While issuing, the settings row is held `FOR SHARE`, and format changes take `FOR UPDATE`, so an invoice is never numbered with a half-changed format. The unique index `ux_invoices_shop_invoice_number` is the final guarantee. Payments use the same table with `document_type = 'payment'`, giving numbers `PAY-000001`, `PAY-000002` and so on.

**Authorized changes.** Both changes need `invoices.numbering.manage` and a reason, and each writes an `invoice_numbering_audit` row:
- `PUT /api/v1/invoice-numbering` changes the format.
- `POST /api/v1/invoice-numbering/reset` sets the next number. Use it, for example, to continue from a paper billing book at 1000, which gives `INV-1000-26`. The next number must be higher than every number already issued in that period, otherwise the API returns `409 sequence_reset_conflict`. Only the previous, current or next financial year can be reset.

**Migration of old settings.** Shop-level `shop_settings.invoice_prefix` and `invoice_sequence` were moved into `invoice_number_settings` and the current financial year's sequence, then dropped. A shop without settings gets the defaults on its first invoice, through an idempotent insert.

## Payment workflow

### Methods

`payment_methods` is per shop. Cash, UPI, bank transfer, card and cheque are seeded when first used. UPI, bank transfer and cheque require a reference number. Shops with `payment_methods.manage` can add their own methods, such as a wallet. Methods are deactivated, never deleted, and at least one must stay active. Each payment stores the method's code and name as a snapshot.

### Recording payments

- **Against one invoice:** `POST /api/v1/invoices/{id}/payments`. The amount must be greater than zero, in paise precision, and at most the outstanding amount. Otherwise the API returns `409 payment_exceeds_outstanding`.
- **From a customer, across invoices:** `POST /api/v1/payments` with `allocations[]`. The allocations must:
  - add up to no more than the amount;
  - each stay within that invoice's outstanding amount;
  - belong to the same customer (`409 invoice_customer_mismatch`);
  - not be on a cancelled invoice.
- **Advances:** any unallocated remainder is kept only when `allowAdvance: true`. Otherwise the API returns `409 unallocated_requires_advance`, so money is never silently over-applied. A payment with no allocations at all is a pure advance. `POST /api/v1/payments/{id}/allocations` later applies unallocated money to an invoice.
- **Payment details:**
  - the payment date: today or earlier, in the shop's time zone;
  - the reference and notes;
  - who received the money (`received_by_user_id`), defaulting to the current user, who must be an active member;
  - who recorded it, and when.

Invoice locks are taken in a fixed order (`FOR UPDATE`, sorted by id), so concurrent payments cannot deadlock or over-pay. A check constraint also forces `outstanding = grand_total − amount_paid` with `0 ≤ amount_paid ≤ grand_total`.

### Statuses

| Stored `payment_status` | Meaning |
|---|---|
| `unpaid` | Nothing paid (a zero-total invoice counts as `paid`) |
| `partially_paid` | `0 < paid < total` |
| `paid` | Nothing outstanding |
| `cancelled` | Invoice cancelled |

**Overdue** is derived on read, never stored. An `unpaid` or `partially_paid` invoice whose due date is before today, in the shop's time zone, is shown as `overdue` with `daysOverdue`. Filtering by `paymentStatus=overdue` uses the same rule. Storing the status would need a scheduled job and would go stale. The derived value is always correct, and the trade-off is that `overdue` is not a stored column.

### Reversals (corrections)

Allocations are append-only:
- **Reversing an allocation** (`POST /payments/{id}/allocations/{allocationId}/reverse`, `payments.reverse` and a reason) adds a negative allocation row that points at the original (`reverses_allocation_id`). The money goes back to the payment's unallocated balance and can be applied again. A unique index allows one reversal per allocation (`409 allocation_already_reversed`).
- **Reversing a payment** (`POST /payments/{id}/reverse`), for example for a bounced cheque, reverses every active allocation and marks the payment `reversed`, keeping the reversal reason and actor. A reversed payment cannot be reinstated.

Every change to an invoice's paid amount writes `invoice_status_history`, with the new paid and outstanding amounts, and bumps its `document_version`.

## PDF process

1. `GET /api/v1/invoices/{id}/pdf` (`invoices.view`) returns the PDF as an attachment, or inline with `?inline=true`. The Angular preview fetches it with the user's token and shows it from a blob URL.
2. If the stored PDF was rendered for the current `document_version`, the stored file is streamed. Otherwise the PDF is rendered from the invoice snapshots and the current allocations, then saved through `IFileStorageService` under `private/tenants/{tenant}/shops/{shop}/invoices/{invoiceId}/v{version}-{guid}.pdf`. The invoice's `pdf_storage_key`, `pdf_document_version` and `pdf_generated_at` are updated. Earlier versions are kept.
3. Keys under `private/` are never served by `/media`: the API returns 404 before static files, and `GetPublicUrl` refuses them. Access always goes through the permission-checked API.

The renderer is `QuestInvoicePdfRenderer`, built on QuestPDF, on A4. It prints:
- a header with the logo, scaled to fit 64 pt without distortion, the seller, the invoice number and dates, place of supply and order number;
- bill-to and ship-to blocks;
- a line table with a repeating header: HSN/SAC, quantity, rate, discount, taxable value, GST % and amount;
- a GST summary by HSN and rate, showing CGST and SGST, or IGST;
- totals with adjustments and round-off, the grand total, paid and balance;
- the amount in words in Indian lakh and crore form ("Rupees One Lakh Twenty-Five Thousand Fifty and Seventy-Five Paise Only");
- payments received, payment instructions, notes and terms, and a signatory block;
- a footer with "Page x of y".

Long invoices flow onto more pages, with a compact continuation header. Cancelled invoices carry a CANCELLED mark and the reason. If the logo has been removed from storage since the invoice was issued, it is left out rather than failing the download.

**Licence.** QuestPDF needs a licence choice: `InvoicePdf:QuestPdfLicense` set to `Community`, `Professional` or `Enterprise`. `appsettings.json` sets `Community`, which is free only for organisations under the QuestPDF revenue threshold. The renderer refuses to start without a value. See pending decisions.

## API

| Method and route | Permission | Purpose |
|---|---|---|
| `GET /api/v1/orders/{id}/invoiceable` | `invoices.view` or `invoices.create` | What can be billed now, plus existing invoices |
| `POST /api/v1/orders/{id}/invoices` | `invoices.create` (+ `pricing.override` for a discount) | Invoice a normal order in full |
| `POST /api/v1/bulk-orders/{id}/invoices` | `invoices.create` (+ `pricing.override` for a discount) | Invoice fulfilled, uninvoiced quantities (`fulfillmentIds` optional) |
| `GET /api/v1/orders/{id}/invoices` | `invoices.view` | Invoices of an order |
| `GET /api/v1/invoices` | `invoices.view` | Paged list. Filters: `invoiceNumber`, `customer`, `customerId`, `orderId`, `fromDate`/`toDate`, `dueFrom`/`dueTo`, `paymentStatus` (incl. `overdue`). Returns totals |
| `GET /api/v1/invoices/{id}` | `invoices.view` | Invoice with lines, adjustments, GST breakdown, payments and history |
| `GET /api/v1/invoices/{id}/pdf[?inline=true]` | `invoices.view` | Download or preview the PDF |
| `POST /api/v1/invoices/{id}/cancel` | `invoices.cancel` | Cancel with a reason (payments must be reversed first) |
| `POST /api/v1/invoices/{id}/payments` | `payments.record` | Record a payment against one invoice |
| `POST /api/v1/payments` | `payments.record` | Record a customer payment with allocations and an optional advance |
| `GET /api/v1/payments` | `payments.view` | Payment history. Filters: customer, invoice, method, status, dates, `hasUnallocated` |
| `GET /api/v1/payments/{id}` | `payments.view` | Payment with allocations |
| `POST /api/v1/payments/{id}/allocations` | `payments.record` | Apply unallocated money to an invoice |
| `POST /api/v1/payments/{id}/allocations/{allocationId}/reverse` | `payments.reverse` | Reverse one allocation (reason) |
| `POST /api/v1/payments/{id}/reverse` | `payments.reverse` | Reverse the whole payment (reason) |
| `GET /api/v1/payment-methods[?includeInactive=true]` | `payments.record`, `payments.view` or `payment_methods.manage` | List methods |
| `POST /api/v1/payment-methods`, `PUT /api/v1/payment-methods/{id}` | `payment_methods.manage` | Add or update a method |
| `GET /api/v1/receivables/outstanding-invoices` | `invoices.view` | Open invoices by due date, with ageing (`current`, `1_30`, `31_60`, `61_90`, `over_90`) |
| `GET /api/v1/receivables/customers` | `invoices.view` | Customer balances: outstanding, overdue, advance, oldest due date |
| `GET /api/v1/customers/{id}/outstanding` | `invoices.view` | One customer's balance (`netBalance = outstanding − advance`) |
| `GET /api/v1/customers/{id}/payment-summary` | `invoices.view` (payments listed only with `payments.view`) | Balance, open invoices, ageing, recent payments, advances |
| `GET /api/v1/invoice-numbering` | `invoices.view` | Format, next number, preview, audit log |
| `PUT /api/v1/invoice-numbering` | `invoices.numbering.manage` | Change the format (reason required) |
| `POST /api/v1/invoice-numbering/reset` | `invoices.numbering.manage` | Set the next number (reason required; forward only) |

Errors use the shared problem format:
- 400: validation;
- 403: missing permission;
- 404: not found, including other tenants and shops;
- 409: a business rule, with a `code` such as:
  - `order_not_invoiceable`, `order_prices_not_locked`, `order_already_invoiced`, `nothing_to_invoice`;
  - `invoice_quantity_exceeded`, `invoice_has_payments`, `invoice_cancelled`;
  - `payment_exceeds_outstanding`, `unallocated_requires_advance`, `allocation_exceeds_unallocated`, `payment_already_reversed`;
  - `sequence_reset_conflict`.

## Permissions

Permission codes are seeded and mapped to roles in data. No code checks role names.

| Permission | Owner / Admin | Manager | Cashier | Sales staff | Inventory |
|---|---|---|---|---|---|
| `invoices.view`, `invoices.create` | ✓ | ✓ | ✓ | — | — |
| `invoices.cancel` | ✓ | ✓ | — | — | — |
| `invoices.numbering.manage` | ✓ | ✓ | — | — | — |
| `payments.view`, `payments.record` | ✓ | ✓ | ✓ | — | — |
| `payments.reverse` | ✓ | ✓ | — | — | — |
| `payment_methods.manage` | ✓ | ✓ | — | — | — |

## Database and ER diagram

Migration `20261207161620_AddInvoicesAndPayments` creates 10 tables. All have tenant and shop columns, composite foreign keys, EF tenant and shop query filters, and **forced RLS** on `current_tenant_id()`.

```mermaid
erDiagram
    SHOPS ||--o| INVOICE_NUMBER_SETTINGS : configures
    SHOPS ||--o{ DOCUMENT_NUMBER_SEQUENCES : "numbers (invoice, payment) per period"
    SHOPS ||--o{ INVOICE_NUMBERING_AUDIT : "logs changes"
    ORDERS ||--o{ INVOICES : "billed by"
    CUSTOMERS ||--o{ INVOICES : owes
    INVOICES ||--|{ INVOICE_ITEMS : contains
    ORDER_ITEMS ||--o{ INVOICE_ITEMS : "billed as"
    ORDER_FULFILLMENTS ||--o{ INVOICE_ITEMS : "billed as"
    INVOICES ||--o{ INVOICE_ADJUSTMENTS : "charges/discounts/round-off"
    INVOICES ||--o{ INVOICE_STATUS_HISTORY : tracks
    SHOPS ||--o{ PAYMENT_METHODS : offers
    CUSTOMERS ||--o{ PAYMENTS : pays
    PAYMENT_METHODS ||--o{ PAYMENTS : "used by"
    PAYMENTS ||--o{ PAYMENT_ALLOCATIONS : "split into"
    INVOICES ||--o{ PAYMENT_ALLOCATIONS : "settled by"
    PAYMENT_ALLOCATIONS ||--o| PAYMENT_ALLOCATIONS : "reversed by"
```

| Table | Key contents |
|---|---|
| `invoices` | Number, sequence key and number, FY, type, status, payment status, dates and terms, party/address/order snapshots, amounts (subtotal → grand total, paid, outstanding), texts, PDF bookkeeping, `document_version`, cancellation fields |
| `invoice_items` | Order item and fulfillment references, line snapshots, HSN, GST, amounts, price/tax JSON |
| `invoice_adjustments` | `discount`, `charge` or `round_off`, with a signed amount |
| `invoice_status_history` | Status and payment-status transitions with paid and outstanding amounts, actor and remark |
| `invoice_number_settings` | One row per shop (see numbering) |
| `document_number_sequences` | `(tenant, shop, document_type, period_key) → last_value` |
| `invoice_numbering_audit` | Previous and new values (JSON), reason, actor |
| `payment_methods` | Per-shop code, name, reference rule, active flag |
| `payments` | Number, customer, method snapshot, amount, allocated and unallocated amounts, advance flag, received-by and recorded-by, reversal fields |
| `payment_allocations` | Payment → invoice amount; negative rows are reversals (`reverses_allocation_id`) |

Money is stored as `numeric(18,2)`, quantities as `numeric(18,4)`, and times as UTC `timestamptz`. Dates are `date` in the shop's calendar.

**Database protections**, in addition to the application rules:
- `billing_reject_change()` triggers:
  - make items, adjustments, history, allocations and numbering audit **append-only**;
  - forbid deleting invoices, payments, methods and settings;
  - forbid `TRUNCATE` on all billing tables.
- `invoices_protect_issued_values` freezes an issued invoice's number, parties, snapshots and amounts. Only payment totals and status, cancellation and PDF fields can change, and a cancelled invoice stays cancelled.
- `payments_protect_recorded_values` freezes a payment's amount and details. A reversed payment stays reversed.
- `invoice_items_check_quantity` stops billing beyond the ordered or fulfilled quantity.
- Check constraints:
  - non-negative amounts;
  - `outstanding = grand_total − amount_paid`, or 0 when cancelled;
  - a cancelled invoice has no payments;
  - cancellation fields are all set together;
  - known status codes.
- Unique indexes on invoice and payment numbers, method codes, one issued full-order invoice per order, and one reversal per allocation.
- Under RLS, append-only tables have only SELECT and INSERT policies for the application role.

## Screens (Angular)

| Route | Screen |
|---|---|
| `/invoices` | Invoice list with filters (number, customer, invoice-date range, payment status incl. overdue, due-date range) and total, paid and outstanding totals |
| `/invoices/:id` | Invoice detail: balance tiles, parties, lines, GST summary, adjustments, payments with reversal, notes and terms, history, cancel, PDF download |
| `/invoices/:id/pdf` | PDF preview (blob iframe) and download |
| `/invoices/generate/:orderId` | Generate invoice; bulk orders choose fulfillments |
| `/invoices/numbering` | Numbering format with live preview, sequence reset, change log |
| `/payments` | Payment history |
| `/payments/new` | Payment entry: customer search, open invoices oldest first, "apply oldest first", explicit advance |
| `/payments/:id` | Payment detail, applying an advance to invoices, reversals |
| `/payments/outstanding` | Outstanding invoices report with ageing |
| `/payments/customers`, `/payments/customers/:id` | Customer balances and the customer payment summary |
| `/payments/methods` | Payment method settings |

Order and bulk-order detail pages show an **Invoices** panel with existing invoices and a generate button. Shop settings now hold the default terms and conditions and payment instructions, and link to invoice numbering.

## Inventory

The repository has no inventory module yet. Invoicing does not depend on inventory: it bills recorded order and fulfillment quantities, and works with inventory disabled. When an inventory module is added, stock movement belongs to fulfillment, not invoicing, so no invoice change should be needed.

## Tests

The backend tests are integration tests against PostgreSQL with the RLS application role:
- `BillingRuleTests`:
  - financial years and number formats (`INV-1000-26`);
  - amount in words;
  - statuses, overdue and ageing;
  - order payment status;
  - a multi-page PDF with logo, and the cancelled mark;
  - the licence requirement.
- `InvoicePaymentApiTests`:
  - normal-order invoicing, with amounts equal to the order and snapshots preserved after master-data changes;
  - duplicate prevention and blocked order cancellation;
  - PDF storage, reuse and re-rendering, and private-key protection;
  - full, partial and multiple payments, and over-payment refusal;
  - allocation, reversal and re-allocation, advances, and payment reversal before cancellation;
  - bulk partial-fulfillment invoicing, with concurrent generation producing exactly one invoice, and the DB quantity trigger;
  - concurrent numbering producing distinct sequential numbers, numbering update, reset, and permissions;
  - overdue derivation, filters, the outstanding report and ageing, and customer balances;
  - tenant, shop and permission isolation, RLS, and immutability triggers.

Frontend: `billing.spec.ts` covers number preview parity, status helpers, money validation, the service routes, and payment-entry allocation and advance rules.

## Returns, credit notes and customer credit (Prompt 15)

Issued invoices can be returned partly or in full. See [sales-returns.md](sales-returns.md). Effects on billing:
- **The invoice is never modified.** Returns produce separate GST credit notes (`CN-` + the invoice numbering format) that copy the invoice lines' snapshots.
- **Cancellation:** an invoice with any non-cancelled, non-rejected return cannot be cancelled (`409 invoice_has_returns`).
- **Refunds** are separate `refund_transactions` (`RFD-…`). They do not change the invoice's `amount_paid`. The total refunded per invoice is capped at what was paid.
- **The reserved `customer_credit` payment method** is seeded with the defaults, hidden from method lists, and cannot be created, edited or used directly (`payment_method_reserved`).
  - Customer credit is used on an invoice through `POST customers/{id}/store-credit/apply`, which records a normal payment with that method.
  - Reversing the payment restores the credit. Its allocations cannot be reversed individually (`customer_credit_allocation_reversal`).
- **Customer balance** responses include `creditBalance`, and `netBalance` = outstanding − advance − credit.
