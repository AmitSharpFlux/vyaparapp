# Prompt 10 Completion Report – Customer-Specific and Customer-Type Pricing

Full module documentation: [customer-pricing.md](customer-pricing.md).

## Delivered

**Pricing priority, in one engine.** The existing `PricingEngineService` was extended, not duplicated. All resolution, including Prompt 09's `/pricing/resolve`, now goes through one pure, deterministic evaluator (`PricingRuleEvaluator`):

1. one-time transaction override;
2. customer-specific price;
3. customer-type rule;
4. the customer's assigned price list;
5. the shop's default price list (or an explicitly selected list).

- Effective dates and active flags apply to every level, and quantity ranges are inclusive.
- Rules at the same level that conflict are never settled by picking one. Saving them is refused (409 `rule_conflict`), the database cannot store them (exclusion constraints), and resolution would report status `conflict` with no price.

**Customer-specific prices**
- Price per customer, SKU and shop, with quantity ranges and effective dates.
- Create, update, deactivate and reactivate; every change needs a reason.
- The customer must be linked to the shop; the database enforces this.
- The standard price list is never touched.
- The list screen shows each special price next to the customer's standard price.

**Customer-type rules**
- A fixed price, a percentage discount (more than 0% and less than 100%), or an amount off the customer's base price.
- Quantity ranges, dates and an explicit priority, so overlapping rules are resolved deterministically.
- Zero and negative results are prevented:
  - an amount discount that would wipe out today's default price is refused when it is saved;
  - at resolution, such a rule returns `invalid_rule` and no price.

**Customer price-list assignments**
- Assign, change from a date (the current assignment ends the day before) and remove, with a timeline.
- Only active lists of the same shop can be assigned; the database enforces the shop match.
- One active assignment per customer and date.
- If the assigned list has no price for the SKU, the default list applies, and the explanation says so.

**Final price resolution**
- Endpoint: `POST /pricing/resolve-customer-price`, taking an optional customer, SKU lines with quantities, a date, an optional selected list, and an optional override.
- It returns the final and base price, discount, line amount, currency, source, the applied rule or price-list row, any conflicts, the override audit, and a step-by-step explanation.

**One-time override (preparation)**
- Requires `pricing.override` and a reason, and applies to a single line.
- It is returned with an audit block (original price, override price, reason, user, time) for the future order line to store.
- Nothing stored changes; tests verify this.

**Pricing history**
- An append-only history (trigger plus read/insert-only RLS) of every customer-specific, customer-type and assignment change.
- Each row has before/after JSON snapshots, old and new price, reason, user and time.

**Angular screens:** customer pricing (search, special prices next to standard prices, add/edit/deactivate), customer type pricing, price list assignment, history, and a live price preview showing source, rule, conflicts and explanation.

**Permissions**
- New: `customer_pricing.view`, `customer_pricing.manage`, `customer_type_pricing.manage`, `customer_price_list.assign`, `customer_pricing.history.view`, `pricing.override`.
- Owner, manager and SaaS admin get all of them.
- Resolving prices needs only `pricing.view`, so sales staff get correct customer prices without seeing or changing the rules.

## Design decisions to review

1. **Conflicts are blocked at the source.** Overlapping rules at the same level are refused when saved and are impossible in the database. The engine's `conflict` status is a safety net for data that somehow breaks those rules; it is covered by unit tests.
2. **Customer-type rules have an explicit `priority`.** 1 is strongest and the default is 100. Overlapping rules are allowed only with different priorities, which is the "explicit priority mechanism" the spec allows.
3. **Discounts use the customer's own base price.** That is the assigned list's price, or else the default list's; a wholesale customer's 10% is taken off the wholesale price.
4. **Assigned list missing a SKU falls through.** When the customer's assigned list has no price for a SKU, the default list applies (levels 4 → 5) instead of reporting a missing price, and the explanation says so.
5. **Rules belong to one shop.** A customer linked to two shops has separate rules in each.
6. **Overrides are returned, not stored.** The override audit block is returned for the order prompt to persist with the order line. No table was added before orders exist.
7. **Rules are edited in place.** Changes are recorded with before/after snapshots. Future orders will store the price and rule they used, so later rule edits never change a confirmed order.

## Fixes found while testing

1. **Refactor regression.** Rerouting Prompt 09's quantity-less `/pricing/resolve` through the new engine made it enforce price-list minimum quantities, so a price with a 2-bag minimum stopped resolving for a request with no quantity. Quantity is now optional in the engine: with no quantity, minimums are reported (as before) rather than enforced.
2. The customer pricing queries didn't load the packaging's selling unit, so mapping a rule would have failed. Found while writing, before the first run.
3. The deferred-constraint save logic from Prompt 09 was extracted into a shared `DeferredConstraintSaver`, used by both pricing repositories.

## Files

### Created

**Backend: domain and application**
- `src/Vyapar.Domain/Entities/Pricing/CustomerPricing.cs`: `CustomerSkuPrice`, `CustomerTypeSkuPrice`, `CustomerPriceListAssignment`, `CustomerPricingHistory`, and the source, rule and action constants
- `src/Vyapar.Application/Pricing/ICustomerPricingRepository.cs`

**Backend: infrastructure**
- `src/Vyapar.Infrastructure/Persistence/Configurations/Pricing/CustomerPricingConfigurations.cs`
- In `src/Vyapar.Infrastructure/Persistence/Repositories/Pricing/`: `CustomerPricingRepository.cs`, `DeferredConstraintSaver.cs`
- `src/Vyapar.Infrastructure/Persistence/Migrations/20261207071029_AddCustomerAndCustomerTypePricing.cs` and its designer file

**Backend: API**
- In `src/Vyapar.Api/Modules/Pricing/`: `PricingRuleEvaluator.cs`, `CustomerPricingController.cs`, `CustomerPricingService.cs`, `CustomerTypePricingService.cs`, `CustomerPriceListAssignmentService.cs`, `CustomerPricingHistoryService.cs`, `CustomerPricingSupport.cs`
- DTOs in `src/Vyapar.Api/Modules/Pricing/DTOs/`: `CustomerPricingRequests.cs` (create/update customer price, create/update customer-type price, assign/remove list, queries), `CustomerPricingResponses.cs`, `ResolveCustomerSkuPriceRequest.cs`, `ResolvedPriceResponse.cs`

**Backend: tests**
- In `tests/Vyapar.Infrastructure.IntegrationTests/`: `PricingEngineTests.cs`, `CustomerPricingApiTests.cs`

**Frontend**
- In `src/app/features/customer-pricing/`: `customer-pricing.models.ts`, `customer-pricing.service.ts`, `customer-pricing.routes.ts`, `customer-pricing.spec.ts`
- Component folders in `src/app/features/customer-pricing/`: `customer-pricing-list/`, `customer-pricing-form/`, `customer-type-pricing/`, `customer-price-list-assignment/`, `customer-pricing-history/`, `customer-price-preview/`

**Docs**
- `documentation/customer-pricing.md`
- this report

### Modified

**Backend**
- `PricingEngineService.cs`: extended into the single resolution path
- `PricingRepository.cs`: uses the shared saver
- `CustomerConfigurations.cs`: mapping unique key
- `PricingConfigurations.cs`: shop-scoped price list key
- `VyaparDbContext.cs`, `AuthorizationConfigurations.cs`, `DependencyInjection.cs`, `VyaparDbContextModelSnapshot.cs`, `PermissionCodes.cs`, `Program.cs`

**Frontend**
- `app.routes.ts`
- the application shell: Customer pricing navigation

**Docs**
- `pricing.md`
- `database-schema.md`
- `authentication-authorization.md`

## Migration

`20261207071029_AddCustomerAndCustomerTypePricing`:
- creates `customer_sku_prices`, `customer_type_sku_prices`, `customer_price_list_assignments` and `customer_pricing_history`, with composite tenant, shop, customer and SKU foreign keys, and check constraints on prices, rule shape, percentage range, quantities, dates and priority;
- adds three deferrable exclusion constraints (`daterange` and `numrange`);
- adds the append-only history triggers and function;
- turns the `customer_shop_mappings` unique index into a unique key, and adds the unique key `(tenant_id, shop_id, price_list_id)` on `price_lists`;
- enables and forces RLS on all four tables (history: read and insert only);
- seeds 6 permissions and 18 role mappings.

It is applied to the local development database on port 55432, and to the test database on every test run.

## API endpoints

| Area | Endpoints |
|---|---|
| Customer prices | `GET/POST /api/v1/customers/{customerId}/sku-prices`, `PUT /customer-sku-prices/{id}`, `PUT /customer-sku-prices/{id}/activation` |
| Customer-type rules | `GET/POST /customer-type-prices`, `PUT /customer-type-prices/{id}`, `PUT /customer-type-prices/{id}/activation` |
| Assignments | `GET/POST /customers/{customerId}/price-list-assignments`, `POST /customers/{customerId}/price-list-assignments/remove` |
| History | `GET /customer-pricing/history` |
| Resolution | `POST /pricing/resolve-customer-price`; `POST /pricing/resolve` (Prompt 09) now uses the same engine |

Parameters and permissions are in [customer-pricing.md](customer-pricing.md#api).

## Tests

**Backend: 137 passed, 0 failed (15 new).** All 122 earlier tests still pass, including the Prompt 09 pricing tests now running through the extended engine.
- 6 pricing-engine unit tests with no database: priority chain, quantity tiers and list minimums, conflicts and priority, discounts and invalid rules, override isolation and audit, determinism.
- 9 integration scenarios, run as the non-superuser role with RLS enforced:
  - the spec's example: A ₹115 special, B ₹110 via the wholesale list, C ₹105 via the distributor rule, D ₹120 default;
  - quantity tiers, overlap refusal, validation, future-dated rules, update and deactivation history;
  - type discounts, priority, base from the assigned list, and discount validation;
  - assignment change, fall-back and removal, plus shop and active checks;
  - override isolation: nothing stored changes, and the permission is required;
  - missing, unknown and invalid inputs;
  - permissions;
  - shop and business isolation;
  - database exclusion, check and foreign-key constraints, append-only history and RLS.

**Frontend: 46 passed, 0 failed (7 new).** The production build has no budget warnings.

**Manual smoke test** against the running API, using a fresh user:
- the spec's table: A ₹115 (CUSTOMER_SPECIFIC), B ₹110 (CUSTOMER_PRICE_LIST), C ₹105 (CUSTOMER_TYPE), D ₹120 (SHOP_DEFAULT_PRICE_LIST);
- an overlapping special price was refused with 409 `rule_conflict`;
- an override to ₹99 returned the original ₹115 and a line total of 198, and the next resolution was ₹115 again;
- history held one row, the creation of the special price.

## Pending

- **Order and billing prompts:** storing the resolved price and override audit on order lines; the price-lock point (the setting exists); the override UI and workflow.
- Category-wide customer-type rules; rules are per SKU today.
- Customer-specific prices in other currencies; rules use the shop currency.
- GST.
- Bulk import of customer prices.
- Carried over: S3 storage, the production runtime database role, and other businesses' names under RLS.
