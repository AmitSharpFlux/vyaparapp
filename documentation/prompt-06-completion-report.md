# Prompt 06 Completion Report – Customer Management

Full module documentation: [customer-management.md](customer-management.md).

## Delivered

- **Customers belong to a business (tenant)** and are linked to its shops through `customer_shop_mappings`.
  - The list shows the active shop's customers by default; `scope=all` shows the whole business.
  - An existing customer can be added to another shop instead of creating it again.
- **Customer profile**:
  - Every field from the specification.
  - A code generated per business (`CUS-000001`), which concurrent creates cannot repeat.
  - Phone numbers normalized to E.164, keeping the country code.
  - GSTIN (including the check character) and PAN validation.
  - PIN-code validation by country.
- **Customer types** are configurable records. The five system types (Retail, Wholesale, Regular, Distributor, Business) are seeded, and the schema leaves room for business-specific types later.
- **List and search**:
  - Create, edit, view and list customers; activate and deactivate them (no hard deletes).
  - Search by name, company, code, GSTIN or any part of a phone number.
  - Filter by type, active status and shop scope; sort; paginate.
- **Delivery addresses**: add, edit and delete several; exactly one default, enforced by a partial unique index. Deleting the default promotes the oldest remaining address.
- **Credit settings**:
  - Fields: credit allowed, limit (`numeric(18,2)`, never negative, enforced by a database check), due days (0–365), internal notes.
  - Only `customers.credit.manage` can change them or read the notes. No balance calculation.
- **Duplicate warnings** on mobile, alternate and WhatsApp numbers, GSTIN, and name together with PIN or email.
  - Saving returns `409 possible_duplicate` with the matches; the user decides.
  - The form also warns while the user is typing.
  - Records are never merged.
- **CSV and Excel import and export**:
  - Templates for both formats.
  - A validation preview with errors by row and column, then an all-or-nothing commit.
  - Duplicates within the file and against existing customers can be skipped or imported after review.
  - Imports are limited by file size and row count, and the file content is checked against its extension.
  - Exports follow the list filters and are protected against formula injection.
- **Empty states only** for outstanding balance, order history and invoice history.
- **Angular screens**: list, add/edit, details, delivery addresses, credit settings, and import/export.
  - Reactive forms with the same rules as the API, debounced search, pagination and filters.
  - Confirmations, a duplicate-warning dialog, and permission-based visibility and route guards.
  - Loading, error and empty states throughout, and a layout that stacks on phones.
- **Permissions**: `customers.import`, `customers.export` and `customers.credit.manage` are new. Sales staff were narrowed to view, create, update and activate. No code checks role names.

## Fixes found while testing

1. Changing a customer's type returned 500. EF cleared the type navigation, because types are read untracked. The service now reloads the customer after a type change.
2. Linking a customer to a shop counted the shop twice in the response. EF fixup and an explicit collection add both inserted the mapping. The extra add was removed.
3. GSTIN search matched only from the first character, so a PAN-like fragment without the state code found nothing. It is now a contains match.
4. The shop and customer HTTP suites each created a test host against the same database, and the second migration failed on stale pooled connections. Both suites now share one fixture through an xUnit collection, and pools are cleared after the database is recreated.
5. CORS now exposes `Content-Disposition`, so the SPA can read download file names.

## Files

### Created

**Backend: domain and application**
- Domain entities in `src/Vyapar.Domain/Entities/Customers/`: `Customer.cs`, `CustomerType.cs`, `CustomerAddress.cs`, `CustomerCreditSetting.cs`, `CustomerShopMapping.cs`
- Domain validation in `src/Vyapar.Domain/Validation/`: `PhoneNumberNormalizer.cs`, `AddressRules.cs`
- `src/Vyapar.Application/Customers/ICustomerRepository.cs`
- `src/Vyapar.Application/Spreadsheets/ITabularFileService.cs`
- `src/Vyapar.Application/Common/Models/PagedResult.cs`

**Backend: infrastructure**
- `src/Vyapar.Infrastructure/Persistence/Configurations/Customers/CustomerConfigurations.cs`
- `src/Vyapar.Infrastructure/Persistence/Repositories/Customers/CustomerRepository.cs`
- `src/Vyapar.Infrastructure/Spreadsheets/TabularFileService.cs`
- `src/Vyapar.Infrastructure/Persistence/Migrations/20261205081551_AddCustomerManagement.cs` and its designer file

**Backend: API**
- In `src/Vyapar.Api/Modules/Customers/`: `CustomerController.cs`, `CustomerImportController.cs`, `CustomerService.cs`, `CustomerAddressService.cs`, `CustomerCreditService.cs`, `CustomerImportService.cs`, `CustomerDuplicateDetector.cs`, `CustomerValidator.cs`, `CustomerMapper.cs`, and `DTOs/*`
- `src/Vyapar.Api/Configuration/CustomerOptions.cs`

**Backend: tests**
- In `tests/Vyapar.Infrastructure.IntegrationTests/`: `ApiTestFixture.cs` (shared host, extracted from the shop tests), `CustomerManagementApiTests.cs`, `CustomerRuleTests.cs`

**Frontend**
- In `src/app/features/customers/`: `customer.models.ts`, `customer.service.ts`, `customer.service.spec.ts`, `customers.routes.ts`, plus `customer-list/`, `customer-form/`, `customer-details/`, `customer-addresses/`, `customer-credit-settings/` and `customer-import/`
- `src/app/shared/validation/form-validators.ts`: moved from shops and extended with `twoDecimalsValidator`

**Docs**
- `documentation/customer-management.md`
- this report

### Modified

**Backend**
- `VyaparDbContext.cs`: DbSets, query filters, `pg_trgm`
- `AuthorizationConfigurations.cs`: new permissions and the sales-staff scope
- `DependencyInjection.cs`
- Infrastructure `.csproj`: ClosedXML 0.105.1, CsvHelper 33.1.0
- `VyaparDbContextModelSnapshot.cs`
- `ApplicationExceptions.cs`: `BusinessRuleViolationException` code and details
- `GlobalExceptionHandler.cs`
- `PermissionCodes.cs`
- `ShopProfileValidator.cs`: uses the shared phone normalizer
- `Program.cs`: services, options and CORS exposed header
- `appsettings.json`: `Customers` section
- `ShopManagementApiTests.cs`: uses the shared fixture

**Frontend**
- `app.routes.ts`
- `permission.guard.ts`: accepts any of several codes
- the application shell's Customers navigation item
- `_ui.scss`: table, pager, empty state, dialog and description-list primitives
- `features/shops/shop-validators.ts`: now re-exports the shared validators

**Docs**
- `database-schema.md`
- `authentication-authorization.md`

## Migration

`20261205081551_AddCustomerManagement`:
- enables `pg_trgm`;
- creates `customer_types`, `customers`, `customer_addresses`, `customer_credit_settings`, `customer_shop_mappings` and `customer_code_sequences`, with composite FKs, per-business unique constraints, check constraints and search indexes;
- seeds 5 customer types, 3 permissions and their role mappings;
- enables and forces RLS on all six tables.

It is applied to the local development database on port 55432, and to the test database on every test run.

## API endpoints

| Method | Path |
|---|---|
| GET, POST | `/api/v1/customers` |
| GET | `/customers/types` |
| GET, PUT | `/customers/{id}` |
| PUT | `/customers/{id}/activation` |
| POST | `/customers/duplicates/check` |
| POST | `/customers/{id}/link-current-shop` |
| GET, POST | `/customers/{id}/addresses` |
| PUT, DELETE | `/customers/{id}/addresses/{addressId}` |
| PUT | `/customers/{id}/addresses/{addressId}/default` |
| GET, PUT | `/customers/{id}/credit` |
| GET | `/customers/import/template` |
| POST | `/customers/import` |
| GET | `/customers/export` |

Parameters and permissions are in [customer-management.md](customer-management.md#api).

## Tests

**Backend: 58 passed, 0 failed (32 new).**
- 11 HTTP integration scenarios, run under the non-superuser role with RLS enforced. They cover:
  - creating and updating customers, and validation;
  - search, paging, sorting, and the type, status and shop-scope filters;
  - concurrent code generation;
  - the duplicate rules and the confirm flow;
  - multiple and default addresses;
  - credit validation and hidden notes;
  - the permission matrix across 5 roles;
  - import preview, all-or-nothing commit, duplicate handling, XLSX import and file rejection;
  - export filters and formula neutralization;
  - cross-tenant 404s and per-tenant codes;
  - database-level RLS, composite FK and check-constraint enforcement.
- 21 unit cases for phone normalization, the duplicate rules and formula neutralization.

**Frontend: 17 passed, 0 failed (8 new).** The production build passes with no budget warnings.

**Manual smoke test** against the running API, using a fresh user:
- registered a shop and created a customer: `CUS-000001`, with the phone saved as `+919811122333`;
- the same mobile was rejected with 409;
- added a default address; a negative credit limit was rejected with 400 and a valid one saved;
- search by phone fragment worked;
- the CSV export included the delivery address, and CORS exposed the file name.

## Pending

- No screen to manage business-specific customer types. The table and RLS policy support them, but only the five system types exist.
- Credit balances, order history and invoice history wait for the order, invoice and payment modules. The details page shows empty states for them.
- Import runs within one request. 5,000 rows is fine, but much larger files would need a background job and progress reporting.
- Import rows have no "update existing customer by code" mode; every valid row creates a new customer.
- No per-shop staff restriction (carried over from Prompt 05): customer permissions apply to every shop in the business.
- Carried over: production runtime database role, and `GetTenantsAsync` under RLS for users who belong to several businesses.
