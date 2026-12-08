# Prompt 15: Sales Returns, Credit Notes and Replacement Management (Completion Report)

## Summary

Goods on an issued invoice can be returned, in part or in full. Returned quantities are limited to what has not already been returned. The limit is enforced in the API and in a database trigger that holds a lock while it checks.

A return passes through Draft, Pending approval and Approved, and ends as Completed, Rejected or Cancelled.
- Approval and rejection require `returns.approve`, and a rejection must give a reason.
- Every status change is kept in an append-only history.

An approved return is settled by any combination of:
- a **refund**, using any shop payment method and capped at what was paid on the invoice;
- **customer credit**, recorded in a ledger with full history and usable on future invoices;
- a **replacement**, created as a draft order at current prices. The return value is applied as credit, and the customer pays any price difference.

Each return gets one GST **credit note**:
- numbered `CN-` plus the invoice format;
- built from the invoice's frozen snapshots, with either GST reversed or value only;
- given a stored PDF;
- the invoice itself is never modified.

The condition of returned goods is recorded as good, damaged, defective or supplier return. The workflow works whether inventory is enabled or not.

Full detail is in [sales-returns.md](sales-returns.md).

## Migrations

| Migration | Status |
|---|---|
| `20261208045048_AddSalesReturns` | Applied to the local dev DB (port 55432) and the test DB. The Down migration was exercised and the migration re-applied. `has-pending-model-changes` reports none. |

What the migration does:
- **Tables:** creates 10 tables, all with forced RLS:
  - `sales_returns`, `sales_return_items`, `sales_return_approvals`, `sales_return_attachments`, `sales_return_stock_dispositions`;
  - `credit_notes`, `credit_note_items`;
  - `refund_transactions`, `customer_credit_transactions`, `replacement_orders`.
- **Protective triggers and functions:** append-only, no delete and no truncate, plus four new functions:
  - `sales_returns_protect`;
  - `sales_return_items_guard`;
  - `credit_notes_protect`;
  - `customer_credit_transactions_continuity`.
- **Constraints:** check constraints and unique indexes.
- **Document sequences:** adds the `sales_return`, `credit_note` and `refund` types.
- **Permissions:** seeds 5 permissions with role mappings.

## APIs

All routes are under `/api/v1`.

| Area | Endpoints |
|---|---|
| Returnable lines | `GET invoices/{id}/returnable` |
| Returns | `POST/GET returns`, `GET/PUT returns/{id}`, `GET invoices/{id}/returns`, `GET customers/{id}/returns` |
| Workflow | `POST returns/{id}/submit`, `/approve`, `/reject`, `/cancel`, `/complete` |
| Settlement | `POST returns/{id}/refunds`, `/customer-credit`, `/replacements`, `/stock-dispositions` |
| Attachments | `POST returns/{id}/attachments`, `GET returns/{id}/attachments/{attachmentId}` |
| Credit notes | `POST/GET returns/{id}/credit-note`, `GET credit-notes/{id}`, `GET credit-notes/{id}/pdf`, `GET invoices/{id}/credit-notes` |
| Customer credit | `GET customers/{id}/store-credit`, `POST customers/{id}/store-credit/apply` |

These existing endpoints changed:
- `POST invoices/{id}/cancel` now returns `409 invoice_has_returns` when the invoice has returns.
- Customer balance responses now include `creditBalance`.
- Payment methods hide the reserved `customer_credit` method.

New permissions:
- `returns.view`
- `returns.create`
- `returns.resolve`
- `customer_credit.view`
- `customer_credit.apply`

`returns.approve` already existed.

## Files

### Created: backend

- **Domain:**
  - `Vyapar.Domain/Entities/Returns/SalesReturn.cs`
  - `Vyapar.Domain/Entities/Returns/CreditNote.cs`
- **Application:**
  - `Vyapar.Application/Returns/ISalesReturnRepository.cs`, which also holds `IReturnInventoryGateway`
- **Infrastructure:**
  - `Persistence/Configurations/Returns/ReturnsConfigurations.cs`
  - `Persistence/Repositories/Returns/SalesReturnRepository.cs`, which also holds `DeferredReturnInventoryGateway`
  - `Persistence/Migrations/20261208045048_AddSalesReturns.cs` and its `.Designer.cs`
- **API** (`Vyapar.Api/Modules/Returns/`):
  - `ReturnControllers.cs`
  - `ReturnSupport.cs`
  - `SalesReturnService.cs`
  - `SalesReturnApprovalService.cs`
  - `SalesReturnResolutionService.cs`
  - `CreditNoteService.cs`
  - `RefundService.cs`
  - `CustomerCreditService.cs`
  - `CustomerCreditLedger.cs`
  - `DTOs/ReturnRequests.cs`
  - `DTOs/ReturnResponses.cs`
- **Tests:**
  - `tests/Vyapar.Infrastructure.IntegrationTests/SalesReturnApiTests.cs`

### Updated: backend

- **Domain:**
  - `DocumentSequenceTypes`: adds return, credit note and refund.
  - `PaymentMethodCodes`: adds `CustomerCredit`.
- **Application:**
  - `Billing/IBillingRepository.cs`: `CreditBalance` and `GetPaymentMethodByCodeAsync`.
  - `Billing/InvoiceDocument.cs`: an optional credit-note section.
- **Infrastructure:**
  - `VyaparDbContext.cs`
  - `DependencyInjection.cs`
  - `AuthorizationConfigurations.cs`
  - `BillingRepository.cs`: credit balance, and the reserved method seeded and hidden.
  - `Pdf/QuestInvoicePdfRenderer.cs`: credit-note mode.
  - `VyaparDbContextModelSnapshot.cs`
- **API:**
  - `PaymentService.cs`: credit payments, and credit restored on reversal.
  - `PaymentMethodService.cs`: the reserved code is protected.
  - `InvoiceService.cs`: `invoice_has_returns`.
  - `InvoiceNumberingService.cs`: `NextCreditNoteAsync`.
  - `InvoicePdfService.cs`: `RenderCreditNoteAsync`.
  - `ReceivablesService.cs` and `DTOs/BillingResponses.cs`: `CreditBalance`.
  - `PermissionCodes.cs`
  - `Program.cs`

### Created: frontend (`features/returns/`)

- `returns.models.ts`, `returns.service.ts`, `returns.routes.ts`, `returns.spec.ts`
- Components:
  - `return-list`
  - `return-form` (create and edit)
  - `return-detail`
  - `return-approval`
  - `return-refund`
  - `return-replacement`
  - `credit-note-preview`
  - `customer-credit-ledger`

### Updated: frontend

- `app.routes.ts`: adds the `returns` route.
- `shared/layout/application-shell/*`: a "Returns" link under Billing.
- `features/billing/billing.models.ts`: `CustomerBalance.creditBalance`.
- `features/billing/invoice-detail/*`: a "Return goods" action.
- `features/payments/customer-balances`: a return credit column.
- `features/payments/customer-payment-summary`: return credit with a ledger link.

### Documentation

- New: `documentation/sales-returns.md` and this report.
- Updated:
  - `database-schema.md`
  - `authentication-authorization.md`
  - `invoices-payments.md`
  - `orders.md`

## Test results

| Suite | Result |
|---|---|
| Backend `dotnet test` (PostgreSQL, RLS application role) | **177 passed, 0 failed** (171 before; 6 new scenario tests) |
| Frontend `ng test --watch=false` | **69 passed, 0 failed** (61 before; 8 new) |
| `dotnet build` (warnings as errors), `ng build` | Succeeded |

The 6 new backend tests cover:
1. Partial and complete returns, limited to the invoiced quantity.
2. Approval:
   - the permission check;
   - the history trail;
   - the mandatory rejection reason;
   - no settlement before approval.
3. Refund, credit note and stock disposition:
   - refund and customer credit;
   - credit note GST amounts and the PDF;
   - value-only treatment;
   - disposition and completion;
   - the `invoice_has_returns` block.
4. Customer credit and replacement:
   - the customer credit ledger;
   - applying credit to an invoice, and restoring it when the payment is reversed;
   - a replacement with a price difference.
5. Isolation and immutability:
   - tenant and shop isolation, including RLS;
   - private attachments;
   - immutability triggers.
6. Two concurrent returns for the last units, of which exactly one succeeds.

Running the tests surfaced these defects, now fixed:
- **Trigger row lock under RLS.** The quantity trigger locked `invoice_items`, which has no UPDATE policy under RLS, so the lock failed. The trigger now locks the invoice row instead.
- **Saving a return with `submit: true`.** Inserting the return directly as pending tripped the draft-only item guard. The API now saves the return as a draft first and then submits it.
- **Store credit route conflict.** The new route clashed with the existing `customers/{id}/credit` endpoint (credit limit). It is renamed to `store-credit`.

## Design decisions to confirm

1. **One credit note per return.** It is issued automatically at the first settlement, or on demand after approval. An invoice can have several credit notes through several returns.
2. **GST treatment is chosen by the approver.** `reverse_gst` is the default. `value_only` suits late or commercial returns, where tax is not reduced.
3. **Only invoice lines are returned.** Invoice-level charges, discounts and round-off are not credited back.
4. **Refunds do not change the invoice's `amount_paid`.** They are separate refund records, capped at what was paid on the invoice.
5. **Replacement credit is not applied automatically.** The replacement is a draft order, and the return value is issued as customer credit linked to it. Applying that credit to the replacement invoice is a manual step on the ledger screen.
6. **Self-approval is allowed.** A user who holds both `returns.create` and `returns.approve` can approve their own return. Separation of duties can be added if required.
7. **Settled returns cannot be cancelled.** Cancellation is allowed only before any settlement or credit note.

## Pending decisions and limitations

- **Inventory:** there is no inventory module yet. Dispositions are recorded, and `IReturnInventoryGateway` records `pending_inventory_module` for good units (or `not_tracked` when inventory is off). Restocking has to be wired in when the inventory module exists.
- **Supplier returns** are recorded only as a condition. There is no purchase or supplier module to send goods back through.
- **Credit and refund notifications** (SMS or email) are not sent.
- **E-invoicing of credit notes** (IRN) is out of scope, as it is for invoices.

Prompt 16 has not been started and is waiting for approval.
