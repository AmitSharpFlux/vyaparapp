# Prompt 17: Dashboard and Business Reports (Completion Report)

## Summary

The dashboard has been rebuilt and a reports module added. Every figure is computed from the transactional tables (issued invoices, recorded payments, orders, fulfillments, returns, credit notes, stock and the ledger). There are no summary tables to drift.
- **Dashboard:** sales (today, month, period, net of returns, GST), payments by method (customer credit kept separate), outstanding and overdue, invoice payment status, orders by status, pending bulk quantity and fulfillments, customers (total, new, active), returns, low stock, items awaiting approval, a sales trend, top products, and recent orders and payments.
  - Sections follow the user's permissions.
  - Results are cached per tenant and shop in Redis and invalidated after commit.
- **Reports:** 42 reports across sales, orders, payments, customers, products, inventory and returns.
  - Date presets, entity and status filters, sorting, paging, and totals over all matching rows.
  - Inventory reports appear only when the shop tracks inventory.
- **Exports:** CSV, Excel and PDF.
  - Up to 5,000 rows, the file comes back in the response.
  - Larger exports are queued through the outbox, built by the worker, and downloadable only by the requester.
- **UI:**
  - the new dashboard with accessible charts (hover and keyboard tooltips, table view);
  - a report catalogue, a report viewer with filters kept in the URL, and a "My exports" page;
  - a new **Insights → Reports** navigation link.

Definitions, the report list, the API, the export workflow, caching and indexing are in [reports.md](reports.md).

## Migrations

| Migration | Status |
|---|---|
| `20261208110341_AddReportingModule` | Applied to both local databases (ports 55432 and 55433). Down and Up were round-tripped. `has-pending-model-changes` reports none. |

What it does:
- creates `report_exports` with check constraints, FKs, a requester index and forced RLS;
- adds 9 reporting indexes on invoice items, orders, fulfillments, return items, credit notes, refunds, credit transactions and customer shop mappings;
- seeds the `reports.export` permission.

## Files

**Backend: created**
- Domain: `Entities/Reports/ReportExport.cs`
- Application: `Reports/Reporting.cs` (engine, renderer, cache-version and export-store contracts; report query and result types)
- Infrastructure (`Reporting/`):
  - `ReportEngine.cs`, plus the partials `Sales`, `Orders`, `Payments`, `Customers`, `Products`, `Inventory`, `Returns`, `Scopes` and `Dashboard`
  - `ReportFileRenderer.cs`, `ReportExportProcessor.cs` (includes the outbox handler), `ReportExportStore.cs`
  - `ReportCaching.cs` (cache version and the invalidation interceptor)
- Infrastructure (other):
  - `Persistence/Configurations/Reports/ReportConfigurations.cs`
  - `Persistence/Repositories/Billing/CustomerBalanceQuery.cs`: extracted from `BillingRepository`, so the receivables screen and the reports share one definition
  - the migration and its designer file
- API (`Modules/Reports/`): `ReportDtos.cs`, `ReportPeriod.cs`, `ReportAccess.cs`, `ReportService.cs`, `ReportControllers.cs`
- Tests: `ReportsApiTests.cs`

**Backend: updated**
- `BillingConfigurations.cs`, `OrderConfigurations.cs`, `ReturnsConfigurations.cs`, `CustomerConfigurations.cs` (indexes)
- `AuthorizationConfigurations.cs`, `PermissionCodes.cs`
- `VyaparDbContext.cs`, the model snapshot, `DependencyInjection.cs`
- `BillingRepository.cs` (uses `CustomerBalanceQuery`)
- the API and Worker `Program.cs`
- `ApiTestFixture.cs` (in-memory cache; small sync export limit)

**Frontend: created** (`features/reports/`)
- `reports.models.ts`, `reports.service.ts`, `reports.routes.ts`, `reports.spec.ts`
- `shared/report-charts.component.ts` and `report-charts.scss` (bar and line charts), `shared/period-filter.component.ts`
- `report-catalogue/`, `report-viewer/`, `report-exports/`

**Frontend: updated**
- `features/dashboard/dashboard.component.ts`, `.html`, `.scss` (rewritten)
- `app.routes.ts`, the application shell (the Insights → Reports link)
- the placeholder `.gitkeep` was removed

**Docs**
- created: `reports.md`, this report
- updated: `database-schema.md`, `authentication-authorization.md`

## APIs

All routes are under `/api/v1`.
- `GET /dashboard` (`dashboard.access`; sections follow view permissions)
- `GET /reports` (the catalogue)
- `GET /reports/{key}` (one page with totals)
- `GET /reports/{key}/export?format=csv|xlsx|pdf` (`200` with the file, or `202` when queued)
- `GET /reports/exports`, `GET /reports/exports/{id}`, `GET /reports/exports/{id}/download`

Common filters are `preset`/`from`/`to`, `customerId`, `customerTypeId`, `productId`, `productSkuId`, `categoryId`, `warehouseId`, `status`, `groupBy`, `segment`, `bulkOnly`, `sort`, `descending`, `page`, `pageSize` and `shopId`. Errors:
- `400` for an invalid range or a missing required filter;
- `403` for missing permissions;
- `404` for an unknown report, or another user's export;
- `409` with `inventory_disabled`, `export_too_large` or `export_not_ready`.

## Test Results

| Suite | Result |
|---|---|
| Backend build (`TreatWarningsAsErrors`) | 0 warnings, 0 errors |
| Backend tests (`dotnet test`) | **193 / 193 passed**: 186 existing + 7 new `ReportsApiTests` |
| Frontend build (`ng build`) | Succeeded |
| Frontend tests (`ng test`) | **83 / 83 passed**: 77 existing + 6 new in `reports.spec.ts` |

The 7 report tests cover:
- dashboard and report figures against known data, with cancelled records excluded and returns netted;
- date presets, the shop time zone and overdue status;
- permissions per role, tenant isolation and the inventory-disabled state;
- sync exports in all three formats, plus queued exports run through the real outbox handler (requester only);
- cache isolation per tenant and shop, and invalidation after commit;
- bulk orders with partial fulfillment, without double counting;
- every one of the 42 reports run and sorted by each sortable column, and exported to CSV.

Three defects were found and fixed while running the tests:
- Helper methods inside query lambdas could not be translated by EF, which gave generic 400s. The customer and user name lookups are now inline subqueries.
- `sales.sku` failed with `max(uuid)`. It now groups by SKU and product.
- A test assertion assumed stock leaves on invoicing; it leaves on order completion, so the assertion was corrected.

## Pending Decisions

1. **All-shops view.** Reports and the dashboard cover one shop at a time (the active shop, or another one through `shopId`). Is a consolidated view across a business's shops needed?
2. **Line-based sales** (by product, SKU, category, customer and customer type) exclude invoice-level charges and round-off, so their total can differ slightly from period sales. Each such report says so. Should the charges be apportioned to lines instead?
3. **"This month"** means month to date. "Previous month" is the full calendar month.
4. **Failed exports** are marked `failed` and are not retried automatically; the user requests a new one. Exported files are kept indefinitely. Is a retention period, or a clean-up job, needed?
5. **PDF exports** need `InvoicePdf:QuestPdfLicense` set (as invoice PDFs already do). PDFs are capped at 10,000 rows; CSV and Excel at 100,000.
6. **Customer-type filter.** The API supports it on the relevant reports, but the UI does not offer it yet.
7. **Visual check.** The dashboard and charts are covered by component tests and a clean build, but they have not yet been looked at in a running browser. Please check them visually, especially the layout and labels with real data.
8. **Prompt 16 items 1–8** are still open (warehouse choice for orders, when normal orders deduct, inventory switched on mid-flight, return cost, self-approval, back-posting old returns, low-stock delivery, outbox function ownership).
9. **Local configuration.** `appsettings.json` and `appsettings.Development.json` still have uncommitted local edits. They were left untouched and should not be committed.
10. **Git.** Nothing has been committed for Prompts 16 or 17 yet. Should the remote `master` branch be deleted?

Prompt 18 has not been started.
