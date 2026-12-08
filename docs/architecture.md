# Vyapar System Architecture

Status: Proposed for approval  
Date: 2026-12-04  
Scope: Architecture only; no application code is included.

## 1. Executive Summary

Vyapar should begin as a **modular monolith** with separately deployable background workers, an Angular PWA, PostgreSQL as the system of record, Redis as an optional performance and coordination layer, and S3-compatible object storage behind an application abstraction.

This is preferable to initial microservices because pricing, order confirmation, fulfillment, invoicing, payments, returns, and inventory have tightly coupled transaction boundaries. A modular monolith preserves those boundaries, reduces operating complexity, and still permits later extraction of measured hotspots.

Core principles:

- PostgreSQL is authoritative for business data, durable jobs, audit history, and critical events.
- Every tenant-owned record has `tenant_id` and is protected by application filters plus PostgreSQL row-level security.
- Pricing and GST are calculated only by the backend and stored as immutable transaction snapshots.
- Finalized invoices, posted payments, approved returns, and issued credit notes are never rewritten.
- Redis failure may reduce performance but must not block critical sales transactions.
- Inventory is optional and cannot be a required dependency of orders, billing, collections, or returns.
- All present and future order sources use the same processing and pricing engine.
- Tenant, branch, user, source, and audit context are explicit and never hardcoded.

## 2. System Context

```mermaid
flowchart LR
    User[Owner / Staff / Accountant] --> PWA[Angular PWA]
    PWA --> API[ASP.NET Core Web API]
    API --> PG[(PostgreSQL)]
    API --> Redis[(Redis)]
    API --> S3[(AWS S3 through abstraction)]
    API --> Outbox[(Transactional outbox)]
    Worker[.NET Worker Service] --> PG
    Worker --> Redis
    Worker --> S3
    Worker --> External[Email / PDF / future WhatsApp]
    Outbox --> Worker
```

Deployment units:

1. `Vyapar.Api`: stateless ASP.NET Core Web API.
2. `Vyapar.Worker`: independently scalable .NET Worker Service.
3. `Vyapar.Web`: Angular PWA hosted as static assets/CDN content.
4. PostgreSQL: authoritative relational store.
5. Redis: cache, rate-limit counters, and non-authoritative coordination.
6. AWS S3: product images, imports, generated documents, and binary objects.

## 3. Architectural Style

Each module owns its domain rules, services, persistence configuration, contracts, and endpoints. Modules reference only explicitly permitted contracts.

```text
API -> Application -> Domain
API -> Infrastructure
Worker -> Application -> Domain
Worker -> Infrastructure
Infrastructure -> Application abstractions + Domain
```

Avoid generic repositories and names such as `CommonService`. Use aggregate-specific repositories only when useful. EF Core may be used directly in application handlers when clearer than a repository wrapper.

- Commands perform validated state changes within explicit transactions.
- Queries return projection DTOs through read-only EF Core queries.
- Domain events communicate in-process changes; outbox messages communicate reliable asynchronous work.
- REST JSON APIs live under `/api/v1` and expose OpenAPI/Swagger.
- Important commands use idempotency keys and consistent problem details.
- DTOs never expose EF Core entities directly.

## 4. Functional Modules

| Module | Responsibilities |
|---|---|
| Tenancy and Identity | Registration, users, memberships, roles, permissions, branch access, subscription readiness |
| Tenant Settings | Languages, time zone, numbering, price-lock mode, inventory enablement, tax defaults |
| Catalogue | Categories, products, translations, variants, packaging/SKUs, units, HSN/SAC defaults |
| Customers | Customer types, customers, contacts, addresses, tax and credit settings |
| Pricing | Price lists, versions, customer-type prices, customer rules, discounts, price history |
| Orders | Manual, phone, and walk-in intake, confirmation, cancellation, source metadata |
| Fulfillment | Normal fulfillment and partial bulk collections |
| Billing and Tax | GST, invoice numbering, invoices, credit notes |
| Payments | Receipts, methods, allocations, refunds, customer balances |
| Returns | Approval, refund, credit, and replacement execution |
| Inventory | Optional stock ledger, balances, adjustments, reservations, transfers |
| Files and Imports | Storage abstraction, uploads, Excel staging, validation, commit |
| Reporting | Sales, GST, receivables, returns, pricing, and optional inventory |
| Notifications | In-app and external delivery attempts |
| Audit and Integration | Audit history, transactional outbox, inbox/idempotency |
| Subscription | Plans, entitlements, limits, and subscription status |

## 5. Core Domain Model

```text
Tenant
  -> TenantUserMembership
  -> Branch (one default branch initially)
       -> InventoryLocation (one default location when inventory is enabled)
```

Tenant is the security/billing boundary, branch is the operational/document boundary, and inventory location is the physical-stock boundary.

```text
ProductCategory
  -> Product
       -> ProductTranslation
       -> ProductVariant
            -> ProductSku
                 -> ProductSkuTranslation (optional display override)
```

- `Product` is the base item, such as Rice.
- `ProductVariant` is the variety or brand/grade combination.
- `ProductSku` is the sellable packaging option and owns SKU code, unit, pack quantity, barcode, status, and tax classification.
- Localized names are business data, not frontend translation keys.

The distinction between variety, brand, and grade remains an open decision. If tenants need arbitrary characteristics, use structured attributes instead of encoding everything in a variant name.

```text
Order
  -> OrderItem -> OrderItemPriceSnapshot
  -> Fulfillment -> FulfillmentItem
       -> Invoice -> InvoiceItem
  -> PaymentAllocation
  -> SalesReturn -> SalesReturnItem
       -> CreditNote / Refund / ReplacementOrder
```

An order is commercial intent, a fulfillment is an actual collection/delivery, and an invoice is the fiscal sale. This separation enables partial bulk collection and multiple invoices against one order.

## 6. Pricing Architecture

Recommended price precedence, highest first:

1. Authorized one-time order or invoice override.
2. Active customer-specific price rule.
3. Active customer-type price list item.
4. Active tenant default price list item.
5. No price: block confirmation/collection and request an authorized price.

A price list is a stable identity. A price list version has effective dates, lifecycle status, and approval metadata. Published versions are immutable; corrections create new versions. Overlapping active versions for the same scope and SKU are rejected.

The backend price quote contains SKU, quantity, source, unit price, discount, GST mode/components, taxable amount, tax amount, total, currency, rounding, timestamp, optional expiry, and all rule/version identifiers used. It is informational until the configured lock event.

| Order type | Tenant mode | Lock event |
|---|---|---|
| Normal | Confirmation | Store price and tax snapshots at confirmation |
| Normal | Collection | Resolve and snapshot the price for each collected quantity |
| Bulk | Any | Lock agreed price and tax basis for the full quantity at confirmation |

For collection-time locking, an order may retain the latest quote for display, but the fulfillment item stores the immutable final snapshot. Material price changes should be shown before collection finalization.

One-time overrides require permission, a reason, actor/timestamp audit, and optional approval thresholds. They affect only the relevant transaction snapshot and never update a price list.

## 7. GST and Fiscal Architecture

Configuration supports inclusive/exclusive pricing, HSN/SAC, CGST/SGST versus IGST, effective-dated rates, tenant/branch registration, customer GSTIN, place of supply, exempt/zero-rated cases, and future cess if required.

Each finalized invoice item stores HSN/SAC, inclusive/exclusive mode, taxable value, GST rate, component rates/amounts, place of supply, rounding, and source configuration version. Later configuration changes cannot alter prior invoices.

- Draft invoices may change before finalization.
- Finalized invoices receive a number and become immutable.
- Corrections use credit/cancellation/replacement documents rather than editing history.
- Number allocation and finalization occur in one database transaction.
- Recommended sequence scope is tenant + branch + financial year + document type.

Detailed fiscal behavior must be validated by an Indian tax professional before production release.

## 8. Order and Fulfillment Workflows

Order states are `draft`, `pending_confirmation`, `confirmed`, `processing`, `ready_for_collection`, `completed`, and `cancelled`. Bulk fulfillments separately use `pending`, `scheduled`, `in_progress`, `partially_completed`, `completed`, and `cancelled`. Only users with `orders.confirm` can confirm an order or close its remaining quantity.

```mermaid
flowchart TD
    A[Create manual / phone / walk-in order] --> B[Add customer and SKU quantities]
    B --> C[Backend price and GST quote]
    C --> D[Submit for confirmation]
    D --> E{Authorized confirmation?}
    E -- No --> F[Remain pending or reject]
    E -- Yes --> G{Price lock mode}
    G -- Confirmation --> H[Store immutable price snapshots]
    G -- Collection --> I[Store quote and defer final price]
    H --> J[Confirmed order]
    I --> J
    J --> K[Create fulfillment]
    K --> L{Price already locked?}
    L -- No --> M[Resolve collection-time price]
    L -- Yes --> N[Use locked price]
    M --> P[Record fulfillment]
    N --> P
```

```mermaid
flowchart TD
    A[Create bulk draft] --> B[Select exact customer and SKU lines]
    B --> C[Price and GST calculation]
    C --> D[Submit for confirmation]
    D --> E{Shop requires confirmation?}
    E -- Yes --> F[Authorized user confirms]
    E -- No --> F
    F --> G[Lock order price and tax snapshots]
    G --> H[Confirmed bulk order]
    H --> I[Schedule collection or delivery]
    I --> J[Lock order row and validate remaining quantities]
    J --> K[Record partial fulfillment]
    K --> L{All quantities fulfilled?}
    L -- Yes --> M[Complete order]
    L -- No --> N{Close remainder with reason?}
    N -- No --> I
    N -- Yes --> O[Authorized close; retain shortfall reason]
```

Fulfillment and amendment history is stored in `order_fulfillments`, `order_fulfillment_items`, `bulk_order_amendments`, and `bulk_order_amendment_items`. Scheduling reserves quantities; cancelled fulfillments remain in history but no longer reserve or count as fulfilled. Parent-order row locks serialize scheduling, recording, cancellation, remainder closure, and amendments so concurrent requests cannot over-fulfill.

Confirmed order-item price and GST snapshots are copied to fulfillment items. Product or tax configuration changes do not recalculate a confirmed order. A requested price/quantity amendment stores each line's previous snapshot; approval requires an authorized reviewer and recalculates GST using the original tax rate/mode, then stores the approved snapshot. Rejections and cancellations remain auditable.

```mermaid
stateDiagram-v2
    [*] --> Draft
    Draft --> PendingConfirmation: submit when shop requires confirmation
    Draft --> Confirmed: submit when confirmation is not required
    PendingConfirmation --> Confirmed: authorized confirmation
    PendingConfirmation --> Cancelled: reject or cancel
    Confirmed --> Processing: fulfillment recorded or authorized update
    Processing --> ReadyForCollection: authorized status update
    ReadyForCollection --> Processing: partial bulk fulfillment resumes
    Processing --> Completed: normal order completes
    Processing --> Completed: all bulk quantities fulfilled
    Confirmed --> Completed: all quantities fulfilled or remainder closed
    ReadyForCollection --> Completed: all quantities fulfilled or remainder closed
    Draft --> Cancelled: authorized cancellation
    PendingConfirmation --> Cancelled: authorized cancellation
    Confirmed --> Cancelled: authorized cancellation
    Processing --> Cancelled: authorized cancellation
    ReadyForCollection --> Cancelled: authorized cancellation
```

```mermaid
stateDiagram-v2
    [*] --> Pending: unscheduled fulfillment
    [*] --> Scheduled
    Pending --> InProgress
    Scheduled --> InProgress
    Pending --> Cancelled
    Scheduled --> Cancelled
    InProgress --> Cancelled
    InProgress --> PartiallyCompleted: some planned quantity recorded
    InProgress --> Completed: all planned quantity recorded
    PartiallyCompleted --> Cancelled
    Completed --> Cancelled: authorized, reopens order quantities
```

```mermaid
stateDiagram-v2
    [*] --> Requested
    Requested --> Approved: authorized reviewer
    Requested --> Rejected: authorized reviewer with reason
```

Bulk-order API routes:

| Method | Route | Purpose |
|---|---|---|
| `GET`, `POST` | `/api/v1/bulk-orders` | Filtered list, create draft |
| `GET`, `PUT` | `/api/v1/bulk-orders/{orderId}` | Details, update draft |
| `GET` | `/api/v1/bulk-orders/{orderId}/remaining` | Ordered, reserved, fulfilled, remaining quantities |
| `POST` | `/api/v1/bulk-orders/{orderId}/close-remaining` | Authorized short-close with reason |
| `GET`, `POST` | `/api/v1/bulk-orders/{orderId}/fulfillments` | History, schedule a fulfillment |
| `PUT` | `/api/v1/bulk-orders/{orderId}/fulfillments/{fulfillmentId}` | Update pending schedule |
| `POST` | `/api/v1/bulk-orders/{orderId}/fulfillments/{fulfillmentId}/start` | Start fulfillment |
| `POST` | `/api/v1/bulk-orders/{orderId}/fulfillments/{fulfillmentId}/record` | Record collection/delivery quantities |
| `POST` | `/api/v1/bulk-orders/{orderId}/fulfillments/{fulfillmentId}/cancel` | Cancel and release reservations |
| `GET`, `POST` | `/api/v1/bulk-orders/{orderId}/amendments` | Amendment history, request |
| `POST` | `/api/v1/bulk-orders/{orderId}/amendments/{amendmentId}/approve` | Approve requested change |
| `POST` | `/api/v1/bulk-orders/{orderId}/amendments/{amendmentId}/reject` | Reject with reason |

Submission and confirmation reuse `/api/v1/orders/{orderId}/submit` and `/confirm`.

Example schedule request (the `orderItemId` must come from the order; select an exact SKU when creating it):

```json
{
  "scheduledDate": "2026-12-08",
  "fulfillmentType": "collection",
  "notes": "Customer will collect in the morning",
  "items": [
    { "orderItemId": "00000000-0000-0000-0000-000000000001", "plannedQuantity": 20 }
  ]
}
```

An amendment request uses the same order-item identifier and requires a reason. Its response includes previous values and a `previousSnapshot`; approval adds an `approvedSnapshot` containing the recalculated price/tax line. Schedule, record, and amendment endpoints use the existing consistent validation/error response format and require authenticated, shop-authorized users.

```mermaid
erDiagram
    ORDERS ||--|{ ORDER_ITEMS : contains
    ORDERS ||--o{ ORDER_FULFILLMENTS : fulfills
    ORDER_FULFILLMENTS ||--|{ ORDER_FULFILLMENT_ITEMS : contains
    ORDER_ITEMS ||--o{ ORDER_FULFILLMENT_ITEMS : fulfills
    ORDERS ||--o{ BULK_ORDER_AMENDMENTS : amended_by
    BULK_ORDER_AMENDMENTS ||--|{ BULK_ORDER_AMENDMENT_ITEMS : contains
    ORDER_ITEMS ||--o{ BULK_ORDER_AMENDMENT_ITEMS : changes

    ORDERS {
        uuid order_id PK
        uuid tenant_id FK
        uuid shop_id FK
        bool is_bulk_order
        string status
    }
    ORDER_ITEMS {
        uuid order_item_id PK
        uuid order_id FK
        decimal quantity
        decimal unit_price
        jsonb price_snapshot_json
        jsonb tax_snapshot_json
    }
    ORDER_FULFILLMENTS {
        uuid order_fulfillment_id PK
        uuid order_id FK
        int fulfillment_number
        string status
        date scheduled_date
    }
    ORDER_FULFILLMENT_ITEMS {
        uuid order_fulfillment_item_id PK
        uuid order_fulfillment_id FK
        uuid order_item_id FK
        decimal planned_quantity
        decimal fulfilled_quantity
        decimal unit_price
        jsonb price_snapshot_json
        jsonb tax_snapshot_json
    }
    BULK_ORDER_AMENDMENTS {
        uuid bulk_order_amendment_id PK
        uuid order_id FK
        string status
        string reason
    }
    BULK_ORDER_AMENDMENT_ITEMS {
        uuid bulk_order_amendment_item_id PK
        uuid bulk_order_amendment_id FK
        uuid order_item_id FK
        jsonb previous_snapshot_json
        jsonb approved_snapshot_json
    }
```

Inventory availability checks and stock movements are intentionally absent while inventory is disabled or not implemented. Fulfillment remains operational without inventory; inventory-enabled integration is a later dependency.

Future WhatsApp, voice, image, phone, and walk-in adapters create a normalized order draft containing trusted tenant/branch context, source type/reference, customer candidate, parsed item candidates, confidence metadata, attachment references, and an idempotency key. Automated extraction never bypasses human confirmation.

## 9. Returns, Payments, and Replacements

```mermaid
flowchart TD
    A[Create return request against invoice items] --> B[Validate quantity and policy]
    B --> C[Owner approval]
    C --> D{Resolution}
    D -- Refund --> E[Credit note plus refund record]
    D -- Customer credit --> F[Credit note plus account credit]
    D -- Replacement --> G[Create linked replacement order]
    E --> H[Optional inventory receipt]
    F --> H
    G --> H
    H --> I[Close approved return]
```

Rules:

- Return items reference original invoice items and therefore the original fulfillment/order.
- Cumulative approved return quantity cannot exceed invoiced quantity.
- Original orders, fulfillments, and invoices are never overwritten.
- Approval and execution are separate permissions.
- Failed refunds retain their record and provider reference for retry.
- Replacement uses a linked order so normal fulfillment, invoice, and audit rules apply.

Payments use a payment-plus-allocation model:

- One payment may cover multiple invoices.
- One invoice may receive multiple payments.
- Unallocated receipts become customer advance/credit according to approved policy.
- Reversals create compensating records rather than deleting posted payments.
- Partial collection and partial payment remain independent concepts.

## 10. Optional Inventory

Inventory is a ledger attached to fulfillment and return events, not embedded in the core sales model. Recommended components are `inventory_locations`, `stock_movements`, `stock_movement_items`, `stock_balances`, optional `stock_reservations`, `inventory_adjustments`, and future `inventory_transfers`.

When disabled, no availability validation, reservation, or stock movement is required. Orders, fulfillments, invoices, payments, and returns continue normally.

When enabled, the same transaction that finalizes a fulfillment or approved return writes the stock movement. `stock_balances` is a maintained projection; the immutable movement ledger is the source of truth.

Open policies include negative stock, reservation timing, damaged returns, unit conversions, batch/expiry tracking, and physical counts.

## 11. Multi-Tenant Strategy

Use a shared database and shared tables with explicit `tenant_id` columns. Defense in depth:

1. Users select only active memberships.
2. The API creates an immutable request-scoped `TenantContext`.
3. Authorization checks membership, permission, and branch access.
4. EF Core global query filters apply `tenant_id`.
5. Save interceptors require/populate tenant ownership and prohibit tenant changes.
6. PostgreSQL row-level security applies a transaction-local tenant setting.
7. Tenant-scoped uniqueness and critical foreign keys include `tenant_id`.
8. Caches, S3 keys, logs, jobs, and messages include tenant context.
9. Automated tests attempt cross-tenant reads, writes, downloads, and cache access.

Client-provided tenant selection is validated against authenticated memberships. A header alone is never proof of access. Pooled database connections must use transaction-local PostgreSQL settings; the runtime role must not bypass row-level security.

Every background job/outbox message stores trusted `tenant_id`, optional `branch_id`, actor/system identity, correlation ID, and payload version. Workers reconstruct scoped context from persisted metadata.

## 12. Roles and Permissions

Use tenant-scoped permissions rather than hardcoded role behavior. Initial role templates may include Owner, Administrator, Sales Operator, Billing Operator, Accountant, Inventory Manager, and Viewer.

Examples: `catalogue.products.manage`, `pricing.price_lists.publish`, `pricing.order_price.override`, `orders.create`, `orders.confirm`, `fulfillments.create`, `invoices.finalize`, `payments.record`, `returns.approve`, `inventory.adjust`, `reports.financial.view`, and `tenant.users.manage`.

The last owner/administrator must be protected from accidental removal or lockout.

## 13. PostgreSQL Architecture

Conventions:

- Schemas, tables, columns, indexes, and constraints use `snake_case`.
- Tables use meaningful plural names.
- UUID primary keys; application-generated UUIDv7 is recommended for index locality.
- Foreign keys use explicit names such as `fk_order_items_orders_order_id`.
- Tenant-scoped indexes generally begin with `tenant_id`.
- Money uses `numeric(19,4)`, quantities `numeric(19,4)`, and rates suitable fixed decimals.
- Timestamps use UTC `timestamptz`; currency uses ISO codes, initially `INR`.
- Soft deletion is limited to master data. Financial records use statuses and reversals.
- Human-readable numbers are separate from UUID keys.

Recommended schemas and tables:

| Schema | Tables |
|---|---|
| `tenancy` | `tenants`, `tenant_settings`, `tenant_language_settings`, `branches`, `branch_document_sequences`, `user_accounts`, `tenant_user_memberships`, `roles`, `permissions`, `role_permissions`, `membership_roles`, `branch_user_assignments`, `subscription_plans`, `tenant_subscriptions`, `subscription_entitlements` |
| `catalogue` | `product_categories`, `product_category_translations`, `products`, `product_translations`, `product_variants`, `product_variant_translations`, `product_skus`, `product_sku_translations`, `measurement_units`, `tax_categories`, `product_tax_assignments` |
| `customers` | `customer_types`, `customers`, `customer_contacts`, `customer_addresses`, `customer_tax_registrations`, `customer_credit_settings` |
| `pricing` | `price_lists`, `price_list_versions`, `price_list_items`, `customer_type_price_assignments`, `customer_price_rules`, `discount_rules`, `price_change_audits` |
| `sales` | `orders`, `order_items`, `order_status_history`, `order_fulfillments`, `order_fulfillment_items`, `bulk_order_amendments`, `bulk_order_amendment_items`, `order_notes`, `order_price_adjustments`, `order_number_sequences` |
| `billing` | `invoices`, `invoice_items`, `invoice_tax_components`, `credit_notes`, `credit_note_items`, `credit_note_tax_components`, `payments`, `payment_allocations`, `payment_refunds`, `customer_account_entries` |
| `returns` | `sales_returns`, `sales_return_items`, `sales_return_approvals`, `replacement_order_links` |
| `inventory` | `inventory_locations`, `stock_movements`, `stock_movement_items`, `stock_balances`, `stock_reservations`, `inventory_adjustments`, `inventory_transfers` |
| `files` | `stored_files`, `file_upload_sessions`, `file_links` |
| `operations` | `import_jobs`, `import_job_rows`, `background_jobs`, `background_job_attempts`, `outbox_messages`, `inbox_messages`, `notification_messages`, `notification_attempts`, `audit_entries` |
| `reporting` | Descriptive views/materialized views such as `daily_sales_summaries`, `customer_receivable_summaries`, `gst_liability_summaries` |

Important constraints:

- Critical aggregate foreign keys include `tenant_id` to prohibit cross-tenant links.
- SKU and barcode uniqueness is tenant-scoped.
- Published price versions are immutable and effective periods cannot overlap.
- Fulfilled quantity cannot exceed confirmed quantity.
- One fulfillment cannot contain duplicate order-item lines; fulfillment and amendment item links are unique within their parent.
- Only one requested amendment may be pending per order.
- All fulfillment and amendment tables use forced tenant row-level security in addition to tenant/shop-scoped foreign keys and application authorization.
- Returned quantity cannot exceed invoice quantity minus approved returns.
- Allocations cannot exceed payment amount or permitted invoice balance.
- Final document numbers are unique within sequence scope.
- Outbox, inbox, and idempotency identifiers are unique.

Transactional records store references plus historical snapshots for customer identity/address/GSTIN, SKU code/name/package, HSN, tax, pricing source, and unit price. Historical documents must not depend on current master data.

## 14. Backend Structure

```text
backend/
  Vyapar.sln
  Directory.Build.props
  src/
    Vyapar.Api/
      Authentication/ Authorization/ Middleware/ OpenApi/
      Modules/{Catalogue,Customers,Pricing,Orders,Fulfillments,Billing,Payments,Returns,Inventory,Reports}/
    Vyapar.Application/
      Abstractions/ Behaviors/
      Modules/{Tenancy,Catalogue,Customers,Pricing,Orders,Fulfillments,Billing,Payments,Returns,Inventory,Reporting}/
    Vyapar.Domain/
      Shared/ Tenancy/ Catalogue/ Customers/ Pricing/ Orders/ Fulfillments/
      Billing/ Payments/ Returns/ Inventory/
    Vyapar.Infrastructure/
      Persistence/{Configurations,Interceptors,Migrations,Repositories}/
      Caching/ FileStorage/ BackgroundJobs/ Notifications/ Observability/
    Vyapar.Contracts/
      Tenancy/ Catalogue/ Customers/ Pricing/ Orders/ Fulfillments/ Billing/ Payments/ Returns/
    Vyapar.Worker/
      Outbox/ Imports/ Documents/ Notifications/ Images/ Maintenance/
  tests/
    Vyapar.Domain.Tests/
    Vyapar.Application.Tests/
    Vyapar.Infrastructure.IntegrationTests/
    Vyapar.Api.IntegrationTests/
    Vyapar.ArchitectureTests/
```

Standard command pipeline:

1. Authentication and tenant resolution.
2. Authorization and branch access.
3. Request validation.
4. Idempotency check where applicable.
5. Database transaction.
6. Domain/application operation.
7. Audit and outbox persistence.
8. Commit, then cache invalidation.

Validation handles request shape and preconditions; domain methods enforce invariants; database constraints provide concurrency-safe guarantees. A global exception handler maps known failures to stable problem-detail codes without exposing sensitive stack traces.

Use standards-based OpenID Connect/OAuth 2.0 authentication. ASP.NET Core Identity may back local accounts if required. MFA should be available for owners and privileged roles.

## 15. Angular PWA Structure

```text
frontend/
  src/app/
    core/
      authentication/ authorization/ tenant-context/ api/
      error-handling/ logging/ pwa/
    layout/
      application-shell/ navigation/ tenant-switcher/
    shared/
      components/ directives/ pipes/ forms/ models/ utilities/
    features/
      dashboard/
      catalogue/{product-list,product-form,category-list,sku-form}/
      customers/{customer-list,customer-form,customer-details}/
      pricing/{price-list-list,price-list-editor,customer-price-rule-list}/
      orders/{order-list,order-entry,order-confirmation,order-details}/
      fulfillments/{bulk-order-collection,fulfillment-details}/
      billing/{invoice-list,invoice-details,payment-entry}/
      returns/{return-request,return-approval}/
      inventory/ reports/ administration/
    app.routes.ts
    app.config.ts
  src/assets/i18n/{en,hi,mr}.json
```

Frontend rules:

- Route-level lazy loading by feature.
- Angular signals and feature-scoped stores for UI state; no global state library until justified.
- Typed feature API services or generated clients from OpenAPI.
- Reactive forms and reusable validation messages.
- UI language resources remain separate from tenant-entered product translations.
- Route guards improve UX, but backend authorization is authoritative.
- The browser never authoritatively calculates price, tax, balance, returnability, or stock.

Initial PWA support caches the shell, translations, and selected tenant-aware read data. Optional local order drafts may be supported with an unsynced indicator. Confirmation, fulfillment, invoice finalization, payment posting, return approval, and inventory adjustments require an online backend check.

## 16. Redis and Background Processing

Redis is an optimization, never the source of truth. Suitable uses are tenant settings, catalogue and active-price caches, short-lived permission cache, rate-limit counters, non-financial duplicate-work locks, worker wake-up hints, and deduplication hints.

Do not store confirmed orders, price snapshots, invoice numbers, payments, returns, inventory movements, or critical job state only in Redis.

Cache pattern:

1. Cache-aside/read-through.
2. Tenant-prefixed and versioned keys.
3. Bounded TTL plus post-commit invalidation.
4. Safe fallback to PostgreSQL.
5. Circuit-break Redis calls.
6. Optional stampede locks without preventing database fallback.

```mermaid
sequenceDiagram
    participant API
    participant DB as PostgreSQL
    participant Worker
    participant External as S3/PDF/Notification
    API->>DB: Begin transaction
    API->>DB: Write business records
    API->>DB: Insert outbox message
    API->>DB: Commit
    Worker->>DB: Claim message with lease
    Worker->>External: Perform idempotent side effect
    Worker->>DB: Complete or schedule retry
```

PostgreSQL owns outbox and job state. Workers claim rows with leases and concurrency-safe SQL such as `FOR UPDATE SKIP LOCKED`. Redis may notify workers, but database polling ensures Redis outages do not strand work.

Worker categories: outbox dispatch, Excel validation/commit, PDF generation, image processing, notifications, report export, retention/cleanup, and future WhatsApp/AI extraction.

Processing is at least once. Handlers are idempotent, payloads are versioned, retries use backoff, poison jobs remain visible for operator review, and large payloads are stored in S3 rather than embedded in messages.

## 17. File Storage

Define `IFileStorage`-style application operations for upload initiation/completion, authorized download, deletion/retention, and metadata. PostgreSQL stores ownership/metadata; S3 stores bytes.

```text
tenants/{tenant_id}/{purpose}/{yyyy}/{mm}/{file_id}/{sanitized_file_name}
```

- Buckets are private.
- Downloads use short-lived presigned URLs after authorization.
- Validate size, checksum, extension, and detected content type.
- Malware-scan user uploads.
- Never use the original filename as the sole key.
- Apply different lifecycle policies to temporary imports, invoices, and images.
- Audit access to sensitive documents.

## 18. Audit and Observability

Audit tenant/user changes, catalogue/tax changes, price publication/override, order confirmation/cancellation, fulfillment, invoice finalization, payment/reversal, return approval/execution, inventory adjustment, and permission/configuration changes.

Entries include tenant, branch, actor/system context, action, entity/id, correlation ID, timestamp, reason, and safe before/after values. Secrets and payment credentials are excluded.

Use structured logs and OpenTelemetry traces/metrics with tenant, branch, user, correlation, and trace identifiers. Alert on failed invoice finalization, stuck outbox rows, repeated jobs, isolation violations, authentication anomalies, and resource saturation. Never log full personal or fiscal document content.

## 19. Critical Transaction Boundaries

| Operation | Atomic records and effects |
|---|---|
| Tenant registration | Tenant, default branch, owner membership/role, settings, trial subscription, audit, outbox |
| Publish price list | Validate version, publish/activate, audit, invalidation outbox |
| Confirm order | Validate state/permission, resolve required price/tax, snapshots, history, optional reservation, audit, outbox |
| Create fulfillment | Lock order/items, validate remaining, resolve prices, fulfillment/items, summaries, optional stock movement, audit, outbox |
| Finalize invoice | Validate fulfillment, allocate number, snapshots/totals/status, receivable entry, audit, PDF outbox |
| Record payment | Payment, allocations, balances/projections, account entries, audit, receipt outbox |
| Execute return | Validate quantity, approval, return items, credit/refund/replacement, optional stock, audit, outbox |
| Commit import | Validated staging rows, master changes, audit, completion, cache invalidation |

External effects such as PDF rendering, email, S3 post-processing, and future WhatsApp delivery happen after commit through workers.

Concurrency/idempotency rules:

- Optimistic concurrency for editable master data.
- Row locks/atomic SQL for remaining quantity, document sequences, allocations, and returnable quantity.
- Idempotency keys for confirmation, fulfillment, invoice finalization, payments, returns, imports, and callbacks.
- Duplicate requests replay stored results only when the payload matches.
- Database constraints remain the final invariant guard.

## 20. Reporting

Start with PostgreSQL projections, read-only views, and optimized queries. Use materialized views for expensive summaries where delayed refresh is acceptable. Large exports run as background jobs and generate authorized expiring downloads.

Initial reports: daily/monthly sales, sales by SKU/category/customer/type, bulk quantities remaining, fulfillment history, invoices/GST, payments/receivables/statements/aging, returns/refunds/credits/replacements, price overrides, and optional stock/movement reports. Every query and export enforces tenant and branch scope.

## 21. Development Sequence

### Phase 0: Foundations

1. Resolve critical decisions.
2. Create solution/workspace, quality gates, and local infrastructure.
3. Implement tenancy context, authentication, authorization, audit, errors, and observability.
4. Establish migrations, row-level security, test containers, and isolation tests.

### Phase 1: Tenant and master data

Tenant/default branch; users/roles/permissions; settings/languages; catalogue/translations/SKUs; customer types/customers/addresses/tax data.

### Phase 2: Pricing and GST

Price lists and versioning; customer-type/customer rules; discounts/overrides; GST quote calculation; snapshot contracts and exhaustive rule tests.

### Phase 3: Orders

Manual/phone/walk-in drafts; backend quoting; pending confirmation; owner confirmation; both normal-order price-lock modes; cancellation/history/audit.

### Phase 4: Fulfillment, billing, payments

Normal fulfillment; bulk partial collections; invoice finalization/numbering; PDF worker; payments, allocations, statements, and receivables.

### Phase 5: Returns

Return request/approval; credit notes; refund/customer credit; linked replacement orders.

### Phase 6: Optional inventory

Locations; stock ledger/balances; fulfillment/return integration; adjustments; approved reservation behavior; inventory reports. Core sales remains usable without this phase.

### Phase 7: Imports and hardening

Excel staging/validation/commit; reporting; subscriptions/entitlements; scoped PWA caching/offline drafts; performance, backup/restore, security, accessibility, and disaster-recovery tests.

Future phases add WhatsApp, transcription, image/handwriting extraction, AI-assisted matching with human review, multiple branches/warehouses, and transfers.

## 22. Testing Strategy

- Domain tests for pricing, GST, quantity, returns, and state transitions.
- Application tests for authorization, validation, transactions, and idempotency.
- PostgreSQL integration tests for constraints, RLS, concurrency, and migrations.
- API tests using real claims and multiple tenants.
- Angular tests for critical forms, workflows, and permission behavior.
- End-to-end order-to-payment, bulk collection, return, and inventory-disabled scenarios.
- Architecture tests for forbidden dependencies and naming conventions.
- Load tests for search, quotes, confirmation, numbering, and exports.
- Failure tests with Redis unavailable, worker restarts, duplicate messages, and external timeouts.

Non-negotiable tests prove Tenant A cannot query, mutate, infer, download, cache-hit, or report Tenant B data.

## 23. Technical Risks

| Risk | Recommendation |
|---|---|
| Tenant filter omitted | EF filters, PostgreSQL RLS, composite constraints, tenant-aware caches, isolation tests |
| Ambiguous pricing | Formal precedence/effective periods, explainable quotes, immutable snapshots, exhaustive tests |
| GST assumptions | Tax-professional validation and effective-dated immutable tax snapshots |
| Concurrent bulk collections | Row locking/atomic updates and constraints |
| Invoice number races | Transactional allocation by defined sequence scope |
| Redis treated as authoritative | PostgreSQL-backed outbox/jobs and graceful fallback |
| Stale offline transactions | Keep critical finalization online-only; offline drafts first |
| Heavy reports | Read models, pagination, async export, indexes, query budgets |
| Weak module boundaries | Feature naming, explicit contracts, architecture tests |
| Premature microservices | Modular monolith until measured extraction need |
| Cross-tenant S3 access | DB authorization before presigning, scoped keys, short TTL, audit |
| Duplicate side effects | Idempotent handlers and provider idempotency keys |
| Master edits change history | Transaction snapshots and immutable final documents |
| Inventory blocks sales | Optional ledger integration and inventory-disabled tests |
| Multilingual search complexity | Translation tables, locale fallback, measured text indexing |

## 24. Missing Business Decisions

These must be answered before their dependent phase rather than silently assumed.

### Foundation

1. Authentication: email/password, phone OTP, external identity provider, or combinations?
2. Can a user belong to and switch among multiple tenants?
3. India/INR only initially, or configurable country/currency now?
4. Subscription plans, trials, limits, suspension behavior, and billing provider?
5. Data retention, deletion, export, and tenant offboarding requirements?
6. Is tenant/branch GST registration mandatory, optional, or mixed?

### Catalogue and pricing

1. Is one variant name enough, or are brand, grade, variety, size, and attributes separate?
2. Required units/conversions: pieces, packets, kilograms, bags, cartons, litres, custom?
3. Can SKUs be sold in fractional quantities?
4. Are prices branch-specific, tiered by quantity, promotional, or margin-controlled?
5. Can discounts stack and in what order?
6. Who may override prices and what approval thresholds apply?
7. Are customer rules fixed prices, discounts from a list, or both?
8. What rounding policy applies to lines, tax components, and invoice totals?

### Orders and fulfillment

1. Does confirmation reserve stock when inventory is enabled?
2. Can confirmed quantities be amended, or must a change order/version be created?
3. Can normal orders also have multiple partial fulfillments?
4. Is fulfillment pickup, delivery, or both?
5. Are promised dates, delivery routes, drivers, vehicles, or delivery charges required?
6. What happens when collection-time price changes materially?
7. Can bulk orders expire, short-close, or cancel after partial fulfillment?
8. Can collections occur at different branches/warehouses?

### Billing and payments

1. One invoice per fulfillment, consolidation, or splitting?
2. Invoice numbering format and financial-year reset policy?
3. E-invoicing, e-way bill, reverse charge, cess, TCS/TDS, or delivery challans?
4. Are quotations or pro forma invoices required?
5. Supported payment methods and gateways?
6. Advances, credit limits/days, interest, write-offs, and opening balances?
7. External accounting integration expectations?

### Returns and inventory

1. Return window and eligibility rules?
2. Returns without invoices?
3. Sellable/damaged/expired/supplier-return disposition?
4. Replacement at original or current price, and how is the difference settled?
5. Partial return approval?
6. Lot, batch, expiry, or serial tracking?
7. Is negative stock allowed?
8. Are suppliers, purchases, goods receipt, and purchase returns required for usable inventory?

### Language and operations

1. Must all product data be entered in English, Hindi, and Marathi from day one?
2. Translation fallback order?
3. Devanagari search, transliteration, and phonetic matching?
4. Required mobile/tablet/desktop and low-bandwidth support?
5. Exact offline draft expectations?
6. Who operates failed jobs/imports and support tooling?
7. Backup recovery point/time objectives?
8. Production region and data residency?

## 25. Decisions Proposed for Approval

1. Modular monolith plus separate .NET Worker Service.
2. Shared PostgreSQL database with `tenant_id`, EF Core filters, and PostgreSQL RLS.
3. One default branch and optional default inventory location at registration.
4. PostgreSQL-backed transactional outbox/durable jobs; Redis is non-authoritative.
5. Separate, auditable orders, fulfillments, invoices, payments, and returns.
6. Bulk price lock at confirmation; normal lock follows tenant setting.
7. Immutable price, tax, customer, and SKU snapshots on final transactions.
8. Payment allocations plus a customer-account ledger.
9. Optional inventory ledger integrated through fulfillment and returns.
10. Angular feature architecture with critical writes requiring online validation.
11. UUID keys, explicit tenant-scoped constraints, UTC time, and decimal amounts.
12. English/Hindi/Marathi UI resources plus database translations for tenant data.

No application implementation should begin until this architecture and the critical decisions for the next phase are approved.
