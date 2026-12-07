# Customer-Specific and Customer-Type Pricing

This module extends the [pricing module](pricing.md) (Prompt 09) so that the same SKU can have different prices for different customers. It adds:
- special prices for individual customers;
- rules for customer types (fixed price, or a percentage or amount off);
- an assigned price list per customer.

The existing `PricingEngineService` was extended, not duplicated. Every resolution — with or without a customer, including the Prompt 09 `/pricing/resolve` endpoint — goes through one decision procedure, `PricingRuleEvaluator`.

Standard price lists are never changed by customer pricing. One-time overrides never change anything that is stored.

## Pricing priority

```mermaid
flowchart TD
    Q["Resolve price<br/>(shop, customer?, SKU, quantity, date, override?)"] --> O{"One-time override?<br/>(pricing.override)"}
    O -- yes --> OV["TRANSACTION_OVERRIDE<br/>(audit: original, new, reason, user, time)"]
    O -- no --> C{"Customer-specific price<br/>active, in dates, quantity in range"}
    C -- "exactly one" --> CS[CUSTOMER_SPECIFIC]
    C -- "two or more" --> X1["conflict — no price chosen"]
    C -- none --> T{"Customer-type rule<br/>strongest priority among matching"}
    T -- "one at top priority" --> CT["CUSTOMER_TYPE<br/>fixed price, or % / amount off the base price"]
    T -- "two at same priority" --> X2["conflict — no price chosen"]
    T -- none --> L{"Customer's assigned price list<br/>active, in dates, has the SKU"}
    L -- yes --> CL[CUSTOMER_PRICE_LIST]
    L -- no --> D{"Shop default price list<br/>(or a selected list)"}
    D -- yes --> SD["SHOP_DEFAULT_PRICE_LIST<br/>(SELECTED_PRICE_LIST)"]
    D -- no --> M["missing_price / no_price_list — never zero"]
```

- **Matching rules.** Every rule respects its active flag and effective dates. Quantity ranges are inclusive: `min_quantity` empty means 0, and `max_quantity` empty means no upper limit.
- **Price-list minimums.** A price-list row with a minimum selling quantity is skipped when the line's quantity is below it.
- **Fall-through.** If the customer's assigned list has no price for the SKU, resolution falls through to the default list, and the explanation says so.
- **Base price.** This is the price the customer would otherwise pay from a price list: the assigned list, or else the default or selected list. It is returned as `basePrice` so the standard and special prices can be shown together. Customer-type discounts are applied to it.
- **Conflicts** are never settled by picking a price:
  - Saving a rule that would conflict is refused with 409 `rule_conflict`, listing the conflicting rules.
  - PostgreSQL exclusion constraints make conflicting active rules impossible to store.
  - If conflicting rules were present anyway, resolution would return status `conflict`, the conflicting rules, and no price.
- **Customer-type priority.** For overlapping customer-type rules, `priority` (1 is strongest) is the explicit tie-breaker. Overlapping rules with the same priority count as a conflict.

## Pricing source definitions

| Source | Meaning |
|---|---|
| `TRANSACTION_OVERRIDE` | One-time price for this transaction only (future order or billing integration). Needs `pricing.override` and a reason. Never stored as a rule or price. |
| `CUSTOMER_SPECIFIC` | A special price for this customer, SKU and shop (`customer_sku_prices`). |
| `CUSTOMER_TYPE` | A rule for the customer's type (`customer_type_sku_prices`): a fixed price, or a discount on the base price. |
| `CUSTOMER_PRICE_LIST` | The price list assigned to the customer (`customer_price_list_assignments`). |
| `SELECTED_PRICE_LIST` | A list chosen explicitly in the request. It replaces the assigned and default lists. |
| `SHOP_DEFAULT_PRICE_LIST` | The shop's active default price list. |

## Customer-specific pricing workflow

1. **Find the customer.** Open **Customer pricing** and search for the customer (debounced search over the shop's customers).
2. **Add a special price.** Choose the exact SKU with the SKU picker (selection must be confirmed). Enter the price, an optional quantity range and effective dates, and a reason.
   - The customer must be linked to the active shop. This is enforced in the database by a composite foreign key to `customer_shop_mappings`.
   - The SKU must be active.
   - The price must be greater than 0 with 2 decimals.
   - Quantities must be positive, whole for SKUs sold in whole units, and the maximum must be at least the minimum.
   - The start date must be today or later; the end date must be on or after the start.
3. **Overlaps are refused.** A rule overlapping another active rule of the same customer and SKU, in both dates and quantity, returns 409 `rule_conflict`. Non-overlapping quantity tiers are fine, e.g. 1–9 at ₹115 and 10+ at ₹112.
4. **Review.** The list shows each special price next to today's standard price for that customer.
5. **Update or deactivate** with a reason. Each change writes a history row with snapshots of the rule before and after.

## Customer-type pricing workflow

1. Open **Customer type pricing** and choose a type: Retail, Wholesale, Regular, Distributor or Business, plus any business-specific types.
2. **Add a rule for a SKU.** Each rule has a type, a value, a quantity range, a priority (default 100), dates and a description:

   | Rule type | Value | Result |
   |---|---|---|
   | `fixed_price` | A price | That price |
   | `percentage_discount` | More than 0% and less than 100% | Base price × (1 − p/100), rounded to 2 decimals (half away from zero) |
   | `amount_discount` | An amount | Base price − amount |

3. **No zero or negative prices.**
   - An amount discount that would bring today's default price to zero or below is refused when it is saved.
   - At resolution, a discount that would give zero or less returns status `invalid_rule`, never a price.
   - A discount when no base price exists returns the missing-price status.
4. **Overlapping rules** of the same type and SKU must have different priorities (409 `rule_conflict` otherwise). The rule with the lowest priority number among those covering the quantity applies.
5. **Changes** need a reason and are recorded in history.

## Price-list assignment workflow

- **Assign** a price list (it must be an active list of the same shop) from a date, today or later, optionally until an end date.
  - The current assignment ends the day before.
  - Future assignments that the new one overlaps are cancelled.
  - Both are recorded in history.
- **Change** is the same as assign: a new assignment from a date.
- **Remove** ends the assignment from a date, after which the shop's default list applies. A reason is required.
- **Database rules:**
  - At most one active assignment per customer, shop and date (exclusion constraint).
  - The price list must belong to the same shop: composite foreign key `(tenant_id, shop_id, price_list_id)`.
  - The customer must be linked to the shop.

## One-time override (preparation)

`POST /pricing/resolve-customer-price` accepts an optional `override` (`price` and `reason`) for a single line.
- It requires `pricing.override`.
- The price must be greater than 0, and a reason is required.
- The response has `pricingSource = TRANSACTION_OVERRIDE` and an `override` audit block: `originalPrice` (the price that would otherwise apply), `overridePrice`, `reason`, `userId` and `appliedAt`.
- Nothing is written. Tests check that the next resolution, the customer price, the price list and both histories are unchanged.
- The order and billing prompts will store this audit block with the order line.

## Pricing engine

- **Method:** `PricingEngineService.ResolveAsync(PricingQuery)`.
- **Request:** the tenant and shop (from the request context), an optional customer, SKU lines with quantities, the pricing date (default today in the shop's time zone), an optional selected price list, and an optional override.
- **How it works:** the engine loads the effective rules and prices in batches, then calls `PricingRuleEvaluator.Evaluate` for each line. The evaluator is pure: it does no I/O, and equal inputs always give equal decisions. Unit tests check its priority, quantities, conflicts, discounts, overrides and determinism without a database.
- **Prompt 09 endpoint:** `POST /pricing/resolve` (the list-only contract) maps the same result back to its original shape.
- **For order code:** `RequirePriceAsync` returns a priced result or throws 409 `price_not_available`.

### Response structure (`ResolvedPriceResponse`)

| Field | Meaning |
|---|---|
| `status` | `priced`, `conflict`, `invalid_rule`, `missing_price`, `no_price_list`, `price_list_not_applicable`, `sku_not_found`, `sku_inactive`, `customer_not_found` or `invalid_quantity` |
| `productSkuId`, `skuCode`, `customerId`, `customerTypeId`, `quantity`, `pricingDate` | What was priced |
| `sellingPrice` | Final unit price. Null unless `status` is `priced`. |
| `basePrice`, `basePriceSource` | The standard price-list price and where it came from |
| `discountAmount`, `discountPercent` | Base minus final, when both are in the same currency |
| `lineAmount` | Final price × quantity |
| `currencyCode` | Currency of the result |
| `pricingSource` | See the table above |
| `appliedRule` | Kind, id, description, rule type, discount, quantity range, priority and dates of the rule used |
| `priceListId`, `priceListCode`, `priceListItemId`, `listMinQuantity`, `listEffectiveFrom`, `listEffectiveTo` | The price-list row used, if any |
| `conflicts` | The conflicting rules, when `status` is `conflict` |
| `override` | Audit of a one-time override |
| `explanation` | Ordered steps explaining the choice |
| `message` | A short summary |
| `resolvedAt` | When the price was resolved |

## ER diagram

```mermaid
erDiagram
    customers ||--o{ customer_shop_mappings : "linked to"
    customer_shop_mappings ||--o{ customer_sku_prices : "customer in shop"
    customer_shop_mappings ||--o{ customer_price_list_assignments : "customer in shop"
    product_skus ||--o{ customer_sku_prices : "priced"
    customer_types ||--o{ customer_type_sku_prices : "rules"
    product_skus ||--o{ customer_type_sku_prices : "priced"
    price_lists ||--o{ customer_price_list_assignments : "assigned (same shop)"
    shops ||--o{ customer_pricing_history : "audits"

    customer_sku_prices {
        uuid customer_sku_price_id PK
        uuid tenant_id FK
        uuid shop_id FK
        uuid customer_id FK "(tenant, customer, shop) mapping"
        uuid product_sku_id FK "(tenant, sku)"
        numeric selling_price "18,2 > 0"
        char currency_code
        numeric min_quantity "18,4"
        numeric max_quantity "18,4"
        date effective_from
        date effective_to
        varchar reason
        bool is_active "no overlap (exclusion)"
        uuid created_by_user_id
        timestamptz created_at
        timestamptz updated_at
    }
    customer_type_sku_prices {
        uuid customer_type_sku_price_id PK
        uuid tenant_id FK
        uuid shop_id FK
        uuid customer_type_id FK
        uuid product_sku_id FK
        varchar rule_type "fixed_price|percentage_discount|amount_discount"
        numeric fixed_price "18,2"
        numeric discount_percent "5,2 (0,100)"
        numeric discount_amount "18,2"
        numeric min_quantity
        numeric max_quantity
        int priority "1..1000, no overlap at equal priority"
        date effective_from
        date effective_to
        varchar description
        bool is_active
    }
    customer_price_list_assignments {
        uuid customer_price_list_assignment_id PK
        uuid tenant_id FK
        uuid shop_id FK
        uuid customer_id FK "(tenant, customer, shop) mapping"
        uuid price_list_id FK "(tenant, shop, price list)"
        date effective_from
        date effective_to "one active per customer and date"
        bool is_active
        varchar reason
    }
    customer_pricing_history {
        uuid customer_pricing_history_id PK
        uuid tenant_id FK
        uuid shop_id FK
        varchar rule_kind
        uuid rule_id
        varchar action "created|updated|deactivated|reactivated|ended"
        uuid customer_id
        uuid customer_type_id
        uuid product_sku_id
        uuid price_list_id
        numeric previous_price
        numeric new_price
        jsonb previous_values
        jsonb new_values
        varchar reason
        uuid changed_by_user_id
        timestamptz changed_at
    }
```

**Database constraints**
- Check constraints:
  - positive prices;
  - rule shape: exactly one of fixed price, percentage or amount, consistent with `rule_type`;
  - percentage in (0, 100);
  - quantity range (maximum at least the minimum);
  - end date not before start date;
  - priority in 1–1000.
- Three exclusion constraints (`btree_gist`, using `daterange` and `numrange`), deferrable and checked at the end of each save:
  - `ex_customer_sku_prices_no_overlap`;
  - `ex_customer_type_sku_prices_no_overlap` (includes `priority`);
  - `ex_customer_price_list_assignments_no_overlap`.
- `customer_pricing_history` is append-only:
  - a trigger rejects `UPDATE`, `DELETE` and `TRUNCATE`;
  - RLS policies allow only `SELECT` and `INSERT`.

**Row-level security** is forced on all four tables. Rules and history are scoped to a shop: another shop of the same business, even one the customer is linked to, sees none of them.

**Keys added to existing tables (no new copies):**
- `customer_shop_mappings`: the unique index became the unique key `(tenant_id, customer_id, shop_id)`.
- `price_lists`: a unique key `(tenant_id, shop_id, price_list_id)`.

## API

Base path: `/api/v1`. Every operation is limited to the active business and shop.

| Status | Meaning |
|---|---|
| 400 | Field errors |
| 403 | Missing permission |
| 404 | Not found, or it belongs to another shop or business |
| 409 | `rule_conflict`, `customer_not_in_shop`, `price_list_inactive`, `assignment_overlap`, `already_assigned` |

| Method | Path | Permission | Purpose |
|---|---|---|---|
| GET | `/customers/{customerId}/sku-prices?includeInactive=` | customer_pricing.view | Special prices with today's standard price |
| POST | `/customers/{customerId}/sku-prices` | customer_pricing.manage | Create a special price |
| PUT | `/customer-sku-prices/{id}` | customer_pricing.manage | Update (reason required) |
| PUT | `/customer-sku-prices/{id}/activation` | customer_pricing.manage | Deactivate or reactivate (reason required) |
| GET | `/customer-type-prices?customerTypeId=&productSkuId=&includeInactive=` | customer_pricing.view | Customer-type rules |
| POST | `/customer-type-prices` | customer_type_pricing.manage | Create a rule |
| PUT | `/customer-type-prices/{id}` | customer_type_pricing.manage | Update (reason required) |
| PUT | `/customer-type-prices/{id}/activation` | customer_type_pricing.manage | Deactivate or reactivate |
| GET | `/customers/{customerId}/price-list-assignments` | customer_pricing.view | Current assignment and history |
| POST | `/customers/{customerId}/price-list-assignments` | customer_price_list.assign | Assign or change from a date |
| POST | `/customers/{customerId}/price-list-assignments/remove` | customer_price_list.assign | End the assignment (reason required) |
| GET | `/customer-pricing/history?customerId=&customerTypeId=&productSkuId=&page=` | customer_pricing.history.view | Pricing history, newest first |
| POST | `/pricing/resolve-customer-price` | pricing.view (override needs pricing.override) | Final prices for lines |

## Permissions

The application checks permission codes, never role names. The mappings below are seeded data and can be changed.

| Permission | Owner | Manager | Sales staff | Inventory manager | Cashier |
|---|:-:|:-:|:-:|:-:|:-:|
| `customer_pricing.view` | ✓ | ✓ | | | |
| `customer_pricing.manage` | ✓ | ✓ | | | |
| `customer_type_pricing.manage` | ✓ | ✓ | | | |
| `customer_price_list.assign` | ✓ | ✓ | | | |
| `customer_pricing.history.view` | ✓ | ✓ | | | |
| `pricing.override` | ✓ | ✓ | | | |

SaaS Admin holds all permissions.

Resolving a price needs only `pricing.view`. Sales staff therefore already get correct customer prices for order entry, but cannot see or change the rules behind them.

## Angular screens

These live in `features/customer-pricing/`, under **Customer pricing** in the navigation:

| Screen | What it does |
|---|---|
| `customer-pricing-list` | Customer search; the customer's special prices next to the standard price, with status, quantity range and dates; add, edit, deactivate and reactivate |
| `customer-pricing-form` | Exact SKU via the confirm-to-select SKU picker; price; quantity range; dates validated as you type; reason; overlap conflicts shown with the conflicting rules |
| `customer-price-list-assignment` | Current list, assign or change from a date, remove, assignment timeline |
| `customer-price-preview` | SKU, quantity and date; shows final and standard price, difference, line total, source, rule, conflicts, and a "Why this price?" explanation |
| `customer-type-pricing` | Type selector; rules as fixed price, % off or amount off, with quantity, priority and dates; percentage limits and dates validated |
| `customer-pricing-history` | Changes for a customer or customer type, with old and new price, user and reason |

## Testing

```bash
docker start vyapar-test-postgres              # PostgreSQL on 55432 (see development-setup.md)
cd backend
dotnet build -p:UseSharedCompilation=false
dotnet test                                    # creates and migrates vyapar_api_tests itself

export ConnectionStrings__VyaparDatabase="Host=localhost;Port=55432;Database=vyapar;Username=vyapar;Password=vyapar_local_only"
dotnet ef database update --project src/Vyapar.Infrastructure --startup-project src/Vyapar.Infrastructure

cd ../frontend
npx ng test --watch=false
npx ng build
```

**`PricingEngineTests`** are unit tests of the pure evaluator, with no database. They cover:
- the priority chain;
- quantity tiers and fall-through;
- list minimums;
- conflicts at the same level, and priority between type rules;
- percentage and amount discounts, invalid discounts, and discounts without a base price;
- override isolation and audit;
- determinism.

**`CustomerPricingApiTests`** are PostgreSQL integration tests running as the non-superuser role, with RLS enforced. They cover:
- the priority example (customers A–D);
- quantity and date selection;
- validation;
- update and deactivation history;
- type discounts and priorities;
- assignment change, fall-back and removal;
- override isolation (nothing stored changes);
- missing and unknown inputs;
- permissions;
- shop and business isolation;
- database exclusion, check and foreign-key constraints, append-only history and RLS.
