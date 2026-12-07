# Customer Management

Customers belong to a business (tenant) and are linked to one or more of its shops. This module covers customer profiles, configurable customer types, multiple delivery addresses, credit terms, duplicate warnings, and CSV/Excel import and export. Orders, invoices, payments and balances are not part of it. The customer screen shows empty states for those sections, never sample figures.

## Architecture

| Layer | Location | Contents |
|---|---|---|
| Domain | `Vyapar.Domain/Entities/Customers/` | `Customer`, `CustomerType`, `CustomerAddress`, `CustomerCreditSetting`, `CustomerShopMapping`, `CustomerCodeSequence` |
| Domain | `Vyapar.Domain/Validation/` | `PhoneNumberNormalizer` (E.164), `AddressRules` (PIN codes), `TaxIdentifierValidator` (GSTIN/PAN, shared with shops) |
| Application | `Vyapar.Application/Customers/ICustomerRepository.cs` | Repository contract, search criteria, duplicate query |
| Application | `Vyapar.Application/Spreadsheets/ITabularFileService.cs` | CSV/XLSX read and write contract |
| Application | `Vyapar.Application/Common/Models/PagedResult.cs` | Shared paging envelope |
| Infrastructure | `Persistence/Configurations/Customers/CustomerConfigurations.cs` | EF mappings, constraints, indexes, seeded types |
| Infrastructure | `Persistence/Repositories/Customers/CustomerRepository.cs` | Search, streaming export, duplicate candidates, atomic code reservation |
| Infrastructure | `Spreadsheets/TabularFileService.cs` | CsvHelper and ClosedXML implementation, formula-injection protection |
| API | `Vyapar.Api/Modules/Customers/` | Controllers, `CustomerService`, `CustomerAddressService`, `CustomerCreditService`, `CustomerImportService`, `CustomerDuplicateDetector`, `CustomerValidator`, `CustomerMapper`, DTOs |
| Web | `frontend/src/app/features/customers/` | List, form (add/edit), details, addresses, credit settings, import/export, routes, service |

### Tenant and shop scope

- Every customer table except `customer_types` carries `tenant_id`. Isolation has three layers:
  - EF global query filters;
  - the DbContext's cross-tenant write guard;
  - PostgreSQL `FORCE ROW LEVEL SECURITY` policies on `current_tenant_id()`.
- Child tables use composite foreign keys `(tenant_id, customer_id)`. The database therefore cannot attach a row to another tenant's customer, even through a privileged connection.
- No API accepts a tenant id. The tenant always comes from the token, through `TenantResolutionMiddleware`.
- A customer belongs to the business. `customer_shop_mappings` records which shops use it:
  - Creating a customer maps it to the active shop.
  - The list shows the active shop's customers by default; `scope=all` shows the whole business.
  - `POST /customers/{id}/link-current-shop` adds an existing customer to the active shop instead of creating a duplicate.
- Duplicate detection always checks the whole business, never other businesses.

### Customer codes

Codes are `CUS-000001`, `CUS-000002`, … per business. The prefix and digit count can be set in `Customers` options. Numbers come from `customer_code_sequences` through one atomic statement:

```sql
INSERT … ON CONFLICT (tenant_id) DO UPDATE SET last_value = last_value + n RETURNING last_value
```

The row lock serializes concurrent creates within a business, and a test checks 8 parallel creates. Imports reserve their numbers in one batch. A failed transaction can leave a gap in the numbering, which is acceptable for customer codes. `(tenant_id, customer_code)` is unique.

### Phone numbers

All phone numbers are stored in E.164 form:
- Indian mobiles (6–9 followed by 9 digits, with an optional `+91`, `91` or `0` prefix) become `+91XXXXXXXXXX`.
- Other countries need a `+` or `00` country prefix, and the country code is kept.

Storing one form means `98765 43210`, `098765-43210` and `+91 98765 43210` are treated as the same number when searching and checking duplicates.

### Duplicate detection

`CustomerDuplicateDetector` compares the new values with existing customers in the business:

| Reason code | Rule |
|---|---|
| `mobile_number` | Mobile or alternate number equals any of the existing customer's numbers |
| `whatsapp_number` | WhatsApp number equals any of the existing customer's numbers |
| `gstin` | Same GSTIN |
| `name_and_contact` | Same normalized name (case and spacing ignored) **and** same PIN code or email |

A name on its own is never treated as a duplicate.

Create and update return `409` with `code: "possible_duplicate"` and the matches in `details`. The user can then open an existing customer, or resubmit with `confirmDuplicate: true`. Records are never merged automatically.

`POST /customers/duplicates/check` gives the same answer without saving; the form uses it to warn early. When editing, the customer itself is excluded.

## ER diagram

```mermaid
erDiagram
    tenants ||--o{ customers : owns
    customer_types ||--o{ customers : classifies
    customers ||--o{ customer_addresses : "delivers to"
    customers ||--o| customer_credit_settings : "has terms"
    customers ||--o{ customer_shop_mappings : "used in"
    shops ||--o{ customer_shop_mappings : serves
    tenants ||--o| customer_code_sequences : numbers

    customer_types {
        uuid customer_type_id PK
        uuid tenant_id "null = system type"
        varchar type_code
        varchar type_name
        int sort_order
        bool is_active
    }
    customers {
        uuid customer_id PK
        uuid tenant_id FK
        varchar customer_code "unique per tenant"
        varchar customer_name
        varchar normalized_name
        varchar mobile_number "E.164"
        varchar alternate_mobile_number
        varchar whatsapp_number
        varchar email
        uuid customer_type_id FK
        varchar company_name
        varchar gstin
        varchar pan_number
        varchar billing_address_line1
        varchar city
        varchar state
        varchar country
        varchar pin_code
        bool is_active
        timestamptz created_at
        timestamptz updated_at
    }
    customer_addresses {
        uuid customer_address_id PK
        uuid tenant_id FK
        uuid customer_id FK
        varchar label
        varchar address_line1
        varchar pin_code
        bool is_default "one per customer"
    }
    customer_credit_settings {
        uuid customer_credit_setting_id PK
        uuid tenant_id FK
        uuid customer_id FK "unique"
        bool credit_allowed
        numeric credit_limit "18,2 and >= 0"
        int payment_due_days "0 to 365"
        varchar credit_notes
    }
    customer_shop_mappings {
        uuid customer_shop_mapping_id PK
        uuid tenant_id FK
        uuid customer_id FK
        uuid shop_id FK
    }
    customer_code_sequences {
        uuid tenant_id PK
        bigint last_value
    }
```

### Database rules

The migration is `20261205081551_AddCustomerManagement`. All tables use UUID keys, snake_case names and `timestamptz` timestamps. Money columns use `numeric(18,2)`.

| Table | Constraints and indexes |
|---|---|
| `customer_types` | <ul><li>Unique `(tenant_id, type_code)` with NULLS NOT DISTINCT.</li><li>Five system types seeded with `tenant_id = NULL`: Retail, Wholesale, Regular, Distributor, Business.</li><li>The RLS policy allows reading system types and the business's own types, and writing only the business's own types.</li></ul> |
| `customers` | <ul><li>Alternate key `(tenant_id, customer_id)` as the target for composite FKs.</li><li>Unique `(tenant_id, customer_code)`.</li><li>Indexes on `(tenant_id, mobile_number)`, alternate and WhatsApp numbers (filtered), GSTIN (filtered), `(tenant_id, normalized_name)`, and `(tenant_id, customer_type_id, is_active)`.</li><li>A `pg_trgm` GIN index on `normalized_name` for contains-search.</li></ul> |
| `customer_addresses` | <ul><li>Composite FK to customers (cascade delete).</li><li>Partial unique index `ux_customer_addresses_default_per_customer` on `(tenant_id, customer_id) WHERE is_default`.</li></ul> |
| `customer_credit_settings` | <ul><li>One row per customer (unique composite FK).</li><li>Checks: `credit_limit >= 0` and `payment_due_days BETWEEN 0 AND 365`.</li></ul> |
| `customer_shop_mappings` | <ul><li>Composite FKs to customers and to shops `(tenant_id, shop_id)`.</li><li>Unique `(tenant_id, customer_id, shop_id)`.</li></ul> |
| `customer_code_sequences` | <ul><li>Primary key `tenant_id`.</li></ul> |

All six tables have `ENABLE` and `FORCE ROW LEVEL SECURITY`.

## API

Base path: `/api/v1`. All endpoints need a bearer token with an active business.

Errors use the problem-details format:

| Status | Meaning |
|---|---|
| `400` | Field errors in `errors` |
| `403` | Missing permission |
| `404` | Not found, or the record belongs to another business |
| `409` | Possible duplicate, with `code` and `details` |

| Method | Path | Permission | Purpose |
|---|---|---|---|
| GET | `/customers` | view | Paged list. Query: `search`, `customerTypeId`, `isActive`, `scope=shop\|all`, `sortBy=name\|code\|createdAt\|updatedAt`, `sortDirection=asc\|desc`, `page`, `pageSize` (1–100, default 20) |
| GET | `/customers/types` | view | Active customer types |
| GET | `/customers/{id}` | view | Full profile with delivery addresses and credit terms |
| POST | `/customers` | create | Create. Optional `deliveryAddress`; `confirmDuplicate` to save despite warnings |
| PUT | `/customers/{id}` | update | Update profile (`confirmDuplicate` as above) |
| PUT | `/customers/{id}/activation` | delete | `{ "isActive": false }` deactivates; customers are never hard-deleted |
| POST | `/customers/duplicates/check` | view | Possible duplicates for the given values (`excludeCustomerId` when editing) |
| POST | `/customers/{id}/link-current-shop` | create | Make an existing customer available in the active shop |
| GET | `/customers/{id}/addresses` | view | Delivery addresses, default first |
| POST | `/customers/{id}/addresses` | update | Add one (max 20). The first address becomes the default |
| PUT | `/customers/{id}/addresses/{addressId}` | update | Edit one |
| PUT | `/customers/{id}/addresses/{addressId}/default` | update | Make default; returns the list |
| DELETE | `/customers/{id}/addresses/{addressId}` | update | Delete. If it was the default, the oldest remaining address becomes the default. Returns the list |
| GET | `/customers/{id}/credit` | view | Credit terms. `creditNotes` is returned only with `credit.manage` |
| PUT | `/customers/{id}/credit` | credit.manage | Set terms (see rules below) |
| GET | `/customers/import/template?format=xlsx\|csv` | import | Empty template |
| POST | `/customers/import?commit=false\|true&duplicateHandling=skip\|import` | import | Multipart `file`. Validates, and with `commit=true` imports |
| GET | `/customers/export?format=xlsx\|csv&…` | export | Export using the list filters (up to 50,000 rows) |

### Search

`search` matches:
- the customer name or company name (contains, case-insensitive);
- the customer code (prefix);
- the GSTIN (contains);
- any phone number, when the term has 4 or more digits (so `98111 22333` and `811122` both work).

LIKE wildcards in the term are treated as literal characters.

### Credit rules

- `creditLimit` must be zero or more, with at most 2 decimal places.
- When `creditAllowed` is true, `creditLimit` must be greater than zero.
- `paymentDueDays` must be between 0 and 365.
- `creditNotes` has at most 1,000 characters and is visible only to holders of `customers.credit.manage`.

Balances are not calculated in this module.

## Import and export format

Files are `.csv` (UTF-8; comma, semicolon or tab delimiter detected) or `.xlsx` (first worksheet). Limits:
- 5 MB and 5,000 data rows;
- the first row must hold the column headers;
- header names are case-insensitive and columns can be in any order.

The file's content is checked against its extension: an XLSX must be a ZIP package, and a CSV must not contain NUL bytes.

| Column | Required | Notes |
|---|---|---|
| CustomerName | yes | max 200 |
| MobileNumber | yes | Indian 10-digit or `+country` |
| AlternateMobileNumber | | |
| WhatsAppNumber | | |
| Email | | |
| CustomerType | yes | Type name (`Wholesale Customer`) or code (`wholesale_customer`) |
| CompanyName | | |
| Gstin | | Checked, including the check character |
| PanNumber | | Must match the GSTIN when both are given |
| BillingAddressLine1 | yes | |
| BillingAddressLine2 | | |
| City | yes | |
| State | yes | |
| Country | | Default `India` |
| PinCode | yes | 6 digits for India |
| DeliveryAddressLine1, DeliveryAddressLine2, DeliveryCity, DeliveryState, DeliveryPinCode | | Creates the default delivery address. City, state and PIN default to the billing values |
| Notes | | |
| IsActive | | `true/false`, `yes/no`, `1/0`; default true |

The export writes `CustomerCode` first and `CreatedAt` (UTC) last, followed by the columns above in the same order. The delivery columns hold the default delivery address.

### Import workflow

1. **Validate** (`commit=false`). Every row is checked, and the response lists errors by row (the header is row 1) and column. It also lists possible duplicates:
   - rows that repeat an earlier row of the file (`duplicateOfRow`);
   - rows that match existing customers (`existingCustomers`).
2. **Commit** (`commit=true`). The import is all or nothing: if any row has an error, nothing is imported.
   - `duplicateHandling=skip` (default) leaves out possible duplicates.
   - `duplicateHandling=import` imports them after the user has reviewed them.

   Imported customers are mapped to the active shop.

### Formula-injection protection

On export, values starting with `=`, `@`, a tab or a carriage return get a leading apostrophe. So do values starting with `+` or `-` that are not plain numbers; phone numbers such as `+919876543210` stay unchanged. XLSX cells are always written as text, never as formulas.

## Permissions

The application checks permission codes, never role names. The mappings below are seeded data and can be changed.

| Permission | Owner | Manager | Sales staff | Cashier | Inventory manager |
|---|:-:|:-:|:-:|:-:|:-:|
| `customers.view` | ✓ | ✓ | ✓ | | |
| `customers.create` | ✓ | ✓ | ✓ | | |
| `customers.update` | ✓ | ✓ | ✓ | | |
| `customers.delete` (activate or deactivate) | ✓ | ✓ | ✓ | | |
| `customers.import` | ✓ | ✓ | | | |
| `customers.export` | ✓ | ✓ | | | |
| `customers.credit.manage` | ✓ | ✓ | | | |

SaaS Admin holds all permissions. The Angular app hides actions the user cannot perform and guards routes with `permissionGuard`; the API enforces every check regardless.

## Configuration

These settings live in the `Customers` section of `appsettings.json` and are validated at startup:

| Key | Default |
|---|---|
| `CodePrefix` | `CUS-` |
| `CodeDigits` | `6` |
| `DefaultCountry` | `India` |
| `MaxDeliveryAddresses` | `20` |
| `MaxImportRows` | `5000` |
| `MaxImportFileBytes` | `5242880` |
| `MaxExportRows` | `50000` |

## Local testing

```bash
docker start vyapar-test-postgres              # PostgreSQL on 55432 (see development-setup.md)
cd backend
dotnet build -p:UseSharedCompilation=false
dotnet test                                    # creates and migrates vyapar_api_tests itself

# Apply the migration to the local development database
export ConnectionStrings__VyaparDatabase="Host=localhost;Port=55432;Database=vyapar;Username=vyapar;Password=vyapar_local_only"
dotnet ef database update --project src/Vyapar.Infrastructure --startup-project src/Vyapar.Infrastructure

cd ../frontend
npx ng test --watch=false
npx ng build
```

The HTTP integration tests (`CustomerManagementApiTests`) run the real API pipeline as a non-superuser database role, so RLS is enforced as in production. They cover:
- creating and updating customers, and validation;
- search, paging, sorting and the type and status filters;
- shop scope and linking a customer to the active shop;
- concurrent code generation;
- duplicate rules;
- multiple addresses and the default address;
- credit validation and hidden notes;
- the permission matrix;
- import validation, all-or-nothing commit, duplicate handling and XLSX import;
- export filters and formula neutralization;
- tenant isolation at the API level;
- database-level RLS, composite FK and check-constraint enforcement.

`CustomerRuleTests` covers phone normalization, the duplicate rules and formula neutralization without a database.
