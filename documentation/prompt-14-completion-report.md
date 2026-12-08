# Prompt 14 — Invoice and Payment Management: Completion Report

## Summary

Invoices are generated from confirmed orders:
- **normal orders** are invoiced in full;
- **bulk orders** are invoiced by recorded fulfilled quantity.

Every amount is copied from the order's locked price and GST snapshots, so no order, pricing or GST calculation is duplicated. Invoice numbering is configurable (for example `INV-1000-26`), safe under concurrency, and audited. Invoices produce a multi-page A4 PDF that is stored privately.

Payments support:
- cash, UPI, bank transfer, card, cheque and custom methods;
- full, partial and multiple payments, multi-invoice allocation and explicit advances;
- reversals.

Overdue status is derived on read. All financial records are append-only or frozen in the database. Angular screens cover invoices, PDF preview, invoice generation, payment entry and history, receivables reports, the customer payment summary, numbering and payment-method settings.

Full detail is in [invoices-payments.md](invoices-payments.md).

## Migrations

| Migration | Status |
|---|---|
| `20261207161620_AddInvoicesAndPayments` | Applied to the local dev DB (port 55432) and the test DB; `has-pending-model-changes` reports none |

The migration does the following:
- creates 10 tables: `invoices`, `invoice_items`, `invoice_adjustments`, `invoice_status_history`, `invoice_number_settings`, `document_number_sequences`, `invoice_numbering_audit`, `payment_methods`, `payments`, `payment_allocations`;
- applies forced RLS to all of them;
- adds 22 protective triggers: append-only, no delete or truncate, frozen issued values, and the invoice quantity check;
- adds check constraints and unique indexes;
- moves `shop_settings.invoice_prefix` and `invoice_sequence` into the new numbering tables, then drops those columns;
- adds `invoice_terms_text` and `invoice_payment_instructions` to `shop_settings`;
- seeds 5 new permissions with role mappings.

The Down migration restores the dropped columns and copies the prefix back.

## APIs

| Area | Endpoints |
|---|---|
| Generate | `GET orders/{id}/invoiceable`, `POST orders/{id}/invoices`, `POST bulk-orders/{id}/invoices` (fulfilled quantities, optional `fulfillmentIds`) |
| Read | `GET invoices` (paged; filters: number, customer, invoice dates, due dates, payment status incl. overdue; totals), `GET invoices/{id}`, `GET orders/{id}/invoices` |
| PDF | `GET invoices/{id}/pdf[?inline=true]` |
| Cancel | `POST invoices/{id}/cancel` (`invoices.cancel`, reason) |
| Payments | `POST invoices/{id}/payments`, `POST payments` (allocations and `allowAdvance`), `GET payments`, `GET payments/{id}` |
| Allocation and reversal | `POST payments/{id}/allocations`, `POST payments/{id}/allocations/{allocationId}/reverse`, `POST payments/{id}/reverse` |
| Methods | `GET/POST payment-methods`, `PUT payment-methods/{id}` |
| Receivables | `GET receivables/outstanding-invoices` (ageing), `GET receivables/customers`, `GET customers/{id}/outstanding`, `GET customers/{id}/payment-summary` |
| Numbering | `GET/PUT invoice-numbering`, `POST invoice-numbering/reset` |

All routes are under `/api/v1`.

New permissions:
- `invoices.cancel`
- `invoices.numbering.manage`
- `payments.view`
- `payments.reverse`
- `payment_methods.manage`

`invoices.view`, `invoices.create` and `payments.record` already existed.

## Files

### Created — backend

- **Domain** (`Vyapar.Domain/Entities/Billing/`):
  - `Invoice.cs`
  - `InvoiceNumbering.cs`
  - `Payment.cs`
- **Application** (`Vyapar.Application/Billing/`):
  - `InvoiceNumbering.cs`: financial year and number formatter
  - `InvoiceMath.cs`
  - `IndianAmountInWords.cs`
  - `InvoiceDocument.cs`: PDF model and `IInvoicePdfRenderer`
  - `IBillingRepository.cs`
- **Infrastructure:**
  - `Persistence/Configurations/Billing/BillingConfigurations.cs`
  - `Persistence/Repositories/Billing/BillingRepository.cs`
  - `Pdf/QuestInvoicePdfRenderer.cs`
  - `Persistence/Migrations/20261207161620_AddInvoicesAndPayments.cs` and its `.Designer.cs`
- **API** (`Vyapar.Api/Modules/Billing/`):
  - `BillingControllers.cs`
  - `BillingSupport.cs`
  - `InvoiceService.cs`
  - `InvoiceNumberingService.cs`
  - `InvoicePdfService.cs`
  - `PaymentService.cs`
  - `PaymentMethodService.cs`
  - `ReceivablesService.cs`
  - `DTOs/InvoiceRequests.cs`, `DTOs/PaymentRequests.cs`, `DTOs/BillingResponses.cs`
- **Tests** (`tests/Vyapar.Infrastructure.IntegrationTests/`):
  - `BillingRuleTests.cs`
  - `InvoicePaymentApiTests.cs`

### Updated — backend

- `Vyapar.Domain/Entities/ShopSetting.cs`: numbering fields removed; terms and payment instructions added.
- `Vyapar.Application/Storage/IFileStorageService.cs`: `PrivatePrefix` and `OpenReadAsync`.
- `Vyapar.Application/Orders/IOrderRepository.cs` and `Repositories/Orders/OrderRepository.cs`: invoice existence checks.
- `Vyapar.Infrastructure/Storage/LocalFileStorageService.cs`: private keys are never given a public URL.
- `Vyapar.Infrastructure/Persistence/VyaparDbContext.cs`: DbSets and tenant and shop filters.
- `Vyapar.Infrastructure/Persistence/Configurations/ShopSettingConfiguration.cs`.
- `Vyapar.Infrastructure/Persistence/Configurations/Authorization/AuthorizationConfigurations.cs`.
- `Vyapar.Infrastructure/Persistence/Migrations/VyaparDbContextModelSnapshot.cs`.
- `Vyapar.Infrastructure/DependencyInjection.cs` and `Vyapar.Infrastructure.csproj` (QuestPDF).
- `Vyapar.Api/Modules/Authorization/PermissionCodes.cs` and `PermissionGuard.cs` (`RequireAnyAsync`).
- `Vyapar.Api/Modules/Orders/OrderService.cs` (`order_has_invoice`) and `OrderFulfillmentService.cs` (`fulfillment_invoiced`).
- `Vyapar.Api/Modules/Shops/ShopService.cs`, `ShopSettingsService.cs` and `DTOs/UpdateShopSettingsRequest.cs`.
- `Vyapar.Api/Program.cs`: service registration, and a 404 for `/media/private`.
- `Vyapar.Api/appsettings.json`: `InvoicePdf:QuestPdfLicense`.
- `tests/…/ShopManagementApiTests.cs`.

### Created — frontend

- `features/billing/`:
  - `billing.models.ts`, `invoice.service.ts`, `billing.routes.ts`, `pdf-download.ts`
  - components: `invoice-list`, `invoice-detail`, `invoice-pdf-preview`, `invoice-generate`, `invoice-numbering`, `order-invoices-panel`
  - `billing.spec.ts`
- `features/payments/`:
  - `payment.service.ts`, `payment-validators.ts`, `payments.routes.ts`
  - components: `payment-list`, `payment-detail`, `payment-entry`, `invoice-payment-form`, `outstanding-invoices`, `customer-balances`, `customer-payment-summary`, `payment-methods`

### Updated — frontend

- `app.routes.ts`: adds `invoices` and `payments`, and **restores the missing `pricing` and `customer-pricing` routes**. The sidebar linked to them, but they were not registered, so those links fell through to the wildcard redirect.
- `shared/layout/application-shell/*`: Billing navigation section.
- `shared/styles/_ui.scss`: `ui-badge-danger`, `ui-figures`, `ui-num`.
- `features/orders/order-detail/*` and `bulk-order-detail/*`: Invoices panel.
- `features/shops/shop.models.ts` and `shop-settings/*`: prefix and next-number fields removed; terms and payment instructions added; link to numbering.

### Documentation

- New: `documentation/invoices-payments.md` (workflows, numbering, ER diagram, API, PDF process, permissions, screens, tests) and this report.
- Updated: `database-schema.md`, `authentication-authorization.md`, `orders.md`, `shop-management.md`.

## Test results

| Suite | Result |
|---|---|
| Backend `dotnet test`: integration tests on PostgreSQL with the RLS app role | **171 passed, 0 failed** (146 before this prompt; 25 new) |
| Frontend `ng test --watch=false` | **61 passed, 0 failed** (12 new billing tests) |
| `dotnet build` (warnings as errors), `ng build` | Succeeded, no warnings |

The new backend tests cover:
- normal-order invoicing, with GST snapshots preserved after customer, product, shop and price changes;
- duplicate prevention, including concurrent bulk generation that yields exactly one 201 and one 409;
- partial-fulfillment invoicing and the database quantity trigger;
- 8 concurrent invoices receiving distinct sequential numbers;
- reset to 1000 producing `INV-1000-26`, a lower reset being refused, and the numbering audit;
- PDF generation: multi-page, with logo and cancelled mark; stored privately, reused, and re-rendered after a payment;
- full, partial and multiple payments, and refusal of over-payment;
- outstanding amounts, overdue status, ageing and customer balances;
- allocation, reversal, advances and payment reversal;
- cancellation;
- tenant, shop and permission isolation, RLS, and immutability triggers.

Running the tests also surfaced three defects, now fixed:
1. Customer-balance queries failed translation in EF: they used a constructor projection and a `let`-bound subquery. They are rewritten as member-init projections with inline subqueries.
2. Concurrent first invoices in a new shop collided while creating the default numbering settings, returning a 500. Creation is now an idempotent `INSERT … ON CONFLICT DO NOTHING`, and issuing takes a `FOR SHARE` lock on the settings row.
3. The PDF page-count test helper was adjusted to satisfy the analyzer.

## Design decisions to confirm

1. **Numbering moved out of shop settings** into `invoice_number_settings`, so there is one source of truth with its own permission and audit trail. Existing prefixes and sequences were migrated. The shop settings form no longer shows these fields; it links to `/invoices/numbering` instead.
2. **Overdue is derived, not stored.** It is computed on read from the due date and the shop's local date, so no background job is needed and it never goes stale.
3. **Invoices require locked prices.** Normal orders get one full invoice. Bulk orders are invoiced only by recorded fulfilled quantity. Partial invoicing of a normal order is not offered.
4. **Post-tax adjustments.** A charge, a discount (requires `pricing.override`) and an optional round-off may be added at issue. They are printed as separate lines; line prices are never altered.
5. **Cancellation requires payments to be reversed first.** The cancelled number is never reused, and the order can be re-invoiced.
6. **Payment numbers use a fixed `PAY-` prefix**, with a shop-wide sequence that does not reset yearly. Making the prefix configurable would be a small addition.
7. **Default payment methods are seeded lazily**, the first time a shop lists methods.
8. **PDFs are cached per document version.** Older files are kept for the audit trail, but no cleanup policy exists yet.
9. **Inventory:** no inventory module exists, so invoicing is independent of stock. Stock movement should attach to fulfillment, not invoicing.

## Pending decisions and limitations

- **QuestPDF licence:** `appsettings.json` uses `Community`, which is free only below QuestPDF's annual revenue threshold. Please confirm eligibility, or set `InvoicePdf:QuestPdfLicense` to `Professional` or `Enterprise`. The renderer refuses to start without a value.
- **Amounts on the PDF** use an "Rs." prefix. The bundled fonts may not render "₹", and that was not verified on every platform. A font with the rupee glyph can be embedded if preferred.
- **Credit notes and returns** are not implemented. Corrections after payment are cancellation plus re-issue. Returns are a later module.
- **Customer advances** cannot be refunded through the API. They can only be applied to invoices, or the whole payment reversed.
- **E-invoicing** (IRN/QR) and e-way bills are out of scope.

Prompt 15 has not been started and is waiting for approval.
