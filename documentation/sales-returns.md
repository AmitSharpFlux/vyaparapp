# Sales Returns, Credit Notes and Replacements

Goods sold on an issued invoice can be returned, either partly or in full. A return is approved and then settled by one or more of these:
- a **refund**;
- **customer credit**;
- a **replacement** order.

Each approved return gets one GST **credit note**. The original invoice is never modified.

## Workflow

```
Draft ──submit──▶ Pending approval ──approve──▶ Approved ──(settled + credit note + disposition)──▶ Completed
  │                    │       └──reject (reason)──▶ Rejected
  └──cancel──▶ Cancelled ◀──cancel── (also from Approved while nothing is settled)
```

| Status | Who acts | What is allowed |
|---|---|---|
| `draft` | `returns.create` | Edit lines, reason and date; add attachments; submit; cancel |
| `pending_approval` | `returns.approve`, `returns.create` | Approve (choosing the GST treatment) or reject; cancel; add attachments |
| `approved` | `returns.resolve`, `returns.create` | Credit note, refund, customer credit, replacement, stock disposition; complete |
| `rejected`, `completed`, `cancelled` | — | Terminal and locked by a database trigger |

Each response includes `allowedActions`, which lists only the actions the current user may take next. The screens show only those actions.

### Creating a return

- Created against an **issued invoice** (`POST /returns`, `invoiceId`). The invoice's order is recorded as well, so returns can be listed by order, invoice or customer.
- `GET /invoices/{id}/returnable` lists each invoice line with its invoiced, already-returned and returnable quantity.
- **Partial and complete returns:**
  - Quantities are checked against `invoiced − sum(active returns)`.
  - "Active" means not rejected and not cancelled.
  - The check runs in the API (`409 return_quantity_exceeded`).
  - It also runs in the `sales_return_items_guard()` trigger, which locks the invoice row, so two concurrent returns for the last units cannot both succeed.
- Line amounts come from the invoice line's **frozen snapshot**:
  - taxable value, CGST, SGST, IGST, cess and total are each taken pro rata;
  - when a line is returned in full, the exact remainder is used, so rounding never makes the sum differ from the invoice line.
- `submit: true` saves the return and sends it for approval in one call.
- **Return numbers** use `RET-` followed by a shop sequence.
- **Attachments** (photos or proof):
  - PNG, JPEG, WebP or PDF, up to 5 MB each and 10 per return;
  - stored under the private storage prefix and served only through the API.

### Approval

- **Approve** requires `returns.approve`. The approver chooses the GST treatment:
  - `reverse_gst` (default): the credit note reverses the tax at the invoice's rates;
  - `value_only`: the credit is for the value only and output tax is not reduced. This suits returns after the GST time limit, or commercial settlements.
- **Reject** requires a reason (`400` without one).
- Every transition is appended to `sales_return_approvals`, which records the action, from-status, to-status, user, time and remark. That table is append-only.
- A return on a cancelled invoice cannot be approved (`invoice_cancelled`).

### Settlement (resolution)

A return's `resolvedAmount` grows with each settlement and can never exceed `totalAmount` (`409 resolution_exceeds_return`). The methods can be combined: for example, part refund and part credit.

| Resolution | Endpoint | Rules |
|---|---|---|
| **Refund** | `POST /returns/{id}/refunds` | Any active shop payment method except the reserved `customer_credit` (`payment_method_reserved`). A reference is required where the method requires one. The total refunded on the invoice cannot exceed what was paid on it (`refund_exceeds_paid`). An optional `originalPaymentId` must be a payment on this invoice. Numbered `RFD-…`. |
| **Customer credit** | `POST /returns/{id}/customer-credit` | Adds `+amount` to the customer's credit ledger. |
| **Replacement** | `POST /returns/{id}/replacements` | Creates a **draft order** through the normal order workflow, priced with current prices and GST. The applied amount is `min(unsettled return value, order total)`. That amount is issued as customer credit linked to the replacement. If the replacement costs more, the customer pays the difference on the replacement invoice. If it costs less, the rest of the return stays open. Refused when the return is already fully settled (`return_fully_resolved`). |

The first settlement automatically issues the credit note if it does not exist yet.

### Stock disposition

`POST /returns/{id}/stock-dispositions` records the condition of returned units: `good` (restockable), `damaged`, `defective` or `supplier_return`. It can include a location and notes, and quantities may be split across conditions. The total per line cannot exceed the returned quantity (`disposition_exceeds_return`).

**Inventory.** At completion, `IReturnInventoryGateway` is called. Since Prompt 16 it is `InventoryReturnGateway`:
- with inventory on, it posts the dispositions to the default warehouse, linked to the return, and records `applied`:
  - good units go back to sellable stock;
  - damaged and defective units are kept in their own buckets;
  - supplier-return units are received and written out again;
- with inventory off, it records `not_tracked`, and returns work exactly as before;
- returns completed before Prompt 16 keep their `pending_inventory_module` status and are not back-posted.

See [inventory.md](inventory.md#return-integration).

### Completion

`POST /returns/{id}/complete` requires all of the following:
- the credit note exists (`credit_note_required`);
- the return is fully settled (`return_not_resolved`);
- every unit has a disposition (`disposition_incomplete`).

A return can be cancelled while nothing is settled and no credit note exists (`return_already_settled`).

## Credit notes

- One credit note per return (`ux_credit_notes_one_per_return`), created explicitly (`POST /returns/{id}/credit-note`) or automatically at the first settlement.
- **Numbering:** the invoice numbering format with a `CN-` prefix on its own sequence, so `INV-1000-26` becomes `CN-1-26`, `CN-2-26` and so on. The number is unique per shop.
- **Partial:** a credit note covers only the returned quantities, so an invoice can have several credit notes from several returns.
- **GST:** each `credit_note_items` row copies the return line's amounts, which came from the invoice line's GST snapshot, and also keeps the HSN, rate, place of supply and the invoice number and date. For `value_only`, tax is 0 and the taxable value equals the total.
- **Immutability:** `credit_notes_protect()` allows updates only to the stored PDF fields. Items are append-only. The invoice is never modified, and an invoice with returns cannot be cancelled (`409 invoice_has_returns`).
- **PDF:**
  - rendered by the invoice renderer in credit-note mode: titled "CREDIT NOTE", referencing the invoice and return, ending at "Total credit";
  - stored under `private/…/credit-notes/…` and reused;
  - available at `GET /credit-notes/{id}/pdf[?inline=true]`.

## Customer credit

`customer_credit_transactions` is an append-only ledger per customer. Each entry has an `entry_number` and a `balance_after` that a trigger checks for continuity.

| Type | Sign | Source |
|---|---|---|
| `credit_issued` | + | Return settled as credit, or a replacement |
| `credit_applied` | − | Credit used on an invoice |
| `credit_restored` | + | Reversal of a payment made with customer credit |

- **Use on an invoice:** `POST /customers/{id}/store-credit/apply` records a payment with the reserved `customer_credit` method on that invoice, so the invoice's paid and outstanding amounts and status update as usual, and appends `−amount` to the ledger.
  - The amount cannot exceed the balance (`insufficient_customer_credit`).
  - The invoice must belong to the customer (`invoice_customer_mismatch`).
- Reversing that payment restores the credit. Its allocations cannot be reversed individually (`customer_credit_allocation_reversal`).
- **Locking:** a per-customer advisory lock serialises ledger writes, always taken before the invoice row lock.
- **Reserved method:** `customer_credit` is seeded with the default payment methods. It is hidden from method lists and cannot be created, edited or chosen for ordinary payments or refunds.
- **Balances:** the customer balance (`GET customers/{id}/outstanding`, `receivables/customers`) now includes `creditBalance`, where `netBalance = outstanding − advance − credit`.

## API

All routes are under `/api/v1`.

| Area | Endpoints |
|---|---|
| Returnable lines | `GET invoices/{id}/returnable` |
| Returns | `POST returns`, `GET returns` (number, customer, invoice, status, dates; paged), `GET returns/{id}`, `PUT returns/{id}` (draft) |
| History | `GET invoices/{id}/returns`, `GET customers/{id}/returns` |
| Workflow | `POST returns/{id}/submit`, `/approve` (`gstTreatment`, remark), `/reject` (reason), `/cancel` (reason), `/complete` |
| Settlement | `POST returns/{id}/refunds`, `/customer-credit`, `/replacements`, `/stock-dispositions` |
| Attachments | `POST returns/{id}/attachments` (multipart), `GET returns/{id}/attachments/{attachmentId}` |
| Credit notes | `POST/GET returns/{id}/credit-note`, `GET credit-notes/{id}`, `GET credit-notes/{id}/pdf`, `GET invoices/{id}/credit-notes` |
| Customer credit | `GET customers/{id}/store-credit`, `POST customers/{id}/store-credit/apply` |

Business rule failures return `409` with a `code`. Validation failures return `400`, and missing permissions return `403`.

## Permissions

| Permission | Owner | Manager | Cashier | Sales staff |
|---|---|---|---|---|
| `returns.view` | ✓ | ✓ | ✓ | ✓ |
| `returns.create` (create, submit, cancel, attachments, disposition) | ✓ | ✓ | ✓ | ✓ |
| `returns.approve` (approve or reject) | ✓ | ✓ | | |
| `returns.resolve` (refund, credit, replacement, credit note, complete) | ✓ | ✓ | | |
| `customer_credit.view` | ✓ | ✓ | ✓ | |
| `customer_credit.apply` | ✓ | ✓ | ✓ | |

`returns.approve` already existed; the others are new. A replacement also requires `orders.create`. Inventory managers have no return permissions. Services check codes only and never role names.

## Database and ER diagram

Migration `20261208045048_AddSalesReturns`.

```mermaid
erDiagram
  invoices ||--o{ sales_returns : "returned against"
  sales_returns ||--|{ sales_return_items : has
  invoice_items ||--o{ sales_return_items : "returned line"
  sales_returns ||--o{ sales_return_approvals : history
  sales_returns ||--o{ sales_return_attachments : proof
  sales_returns ||--o{ sales_return_stock_dispositions : condition
  sales_return_items ||--o{ sales_return_stock_dispositions : of
  sales_returns ||--o| credit_notes : "one"
  credit_notes ||--|{ credit_note_items : lines
  sales_returns ||--o{ refund_transactions : refunds
  payments ||--o{ refund_transactions : "original payment"
  sales_returns ||--o{ replacement_orders : replacements
  orders ||--o| replacement_orders : "draft order"
  customers ||--o{ customer_credit_transactions : ledger
  sales_returns ||--o{ customer_credit_transactions : issues
  payments ||--o{ customer_credit_transactions : "applied as"
```

All tables:
- carry `tenant_id` and `shop_id`, with composite foreign keys, EF tenant and shop filters, and forced RLS;
- store money as `numeric(18,2)` and quantities as `numeric(18,4)`.

Protection in the database:
- **Append-only** (no update, delete or truncate): approvals, items, credit note items, refunds, credit transactions, dispositions and replacements.
- **`sales_returns_protect()`:** terminal statuses are locked; only valid transitions are allowed; amounts are fixed after draft; `resolved_amount` never decreases and never exceeds the total.
- **`sales_return_items_guard()`:** insert and delete only while draft, plus the returnable-quantity check described above.
- **`credit_notes_protect()`:** only the PDF fields may change.
- **`customer_credit_transactions_continuity()`:** sequential entries, a correct running balance, and never negative.

## Screens (Angular, `/returns`)

| Screen | Route | Permission |
|---|---|---|
| Return list (filters, status badges) | `/returns` | `returns.view` |
| Create return (find invoice, quantities limited to returnable, condition, reason, attachments) | `/returns/new[?invoiceId=]` | `returns.create` |
| Edit draft | `/returns/:id/edit` | `returns.create` |
| Return details (lines, settlements, credit note, disposition, attachments, history, actions) | `/returns/:id` | `returns.view` |
| Approval (GST treatment, approve or reject with reason) | `/returns/:id/approval` | `returns.approve` |
| Refund processing | `/returns/:id/refund` | `returns.resolve` |
| Replacement management | `/returns/:id/replacement` | `returns.resolve` |
| Credit note preview and download | `/returns/credit-notes/:id` | `returns.view` |
| Customer credit ledger (use credit on an invoice) | `/returns/customer-credit/:customerId` | `customer_credit.view` |

Other entry points:
- a "Returns" link in the Billing sidebar section;
- "Return goods" on an issued invoice;
- a return credit column in the customer balances list;
- return credit with a ledger link in the customer payment summary.

## Tests

The backend file `SalesReturnApiTests.cs` runs against PostgreSQL with the RLS application role and covers:
- partial and complete returns limited to the invoiced quantity;
- approval permissions, history, the mandatory rejection reason, and settlement gating;
- refund, customer credit and the credit note:
  - GST amounts, numbering and the PDF;
  - value-only treatment and disposition;
  - completion, and the block on cancelling an invoice that has returns;
- the customer credit ledger:
  - applying credit, and the restore on reversal;
  - a replacement with a price difference;
- tenant, shop and RLS isolation, private attachments, and immutability triggers;
- concurrent returns for the last units, where only one succeeds.

The frontend file `returns.spec.ts` covers money rounding, line estimates, quantity validation, status labels, every service URL, and the return form (query-string invoice, over-quantity block, create and submit payload).
