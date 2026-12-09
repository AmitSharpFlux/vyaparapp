# Authentication and Authorization

## Architecture

Vyapar uses ASP.NET Core JWT bearer authentication with short-lived access tokens and opaque rotating refresh tokens. Passwords use ASP.NET Core `PasswordHasher<TUser>` (PBKDF2). Refresh, reset, and verification tokens are generated with a cryptographic RNG and only SHA-256 hashes are stored.

The browser keeps the access token in session storage and memory. The refresh token is an `HttpOnly`, `Secure`, `SameSite=Strict` cookie scoped to `/api/v1/auth`; JavaScript cannot read it. Production JWT signing material is supplied through `Jwt__SigningKey` or a secret provider.

Login is limited to five requests per minute per rate-limiter partition. Forgot-password always returns `202 Accepted`, whether or not an account exists. Development email delivery logs reset information only at Debug level and must be replaced by a production provider.

## Token Workflow

1. Login validates the active user and password and returns an unscoped access token plus the user's active memberships.
2. `select-tenant` verifies `tenant_users`; it never trusts an arbitrary tenant header.
3. The API validates the default/selected shop belongs to that tenant and issues a scoped token containing signed `tenant_id` and `shop_id` claims.
4. Tenant middleware revalidates membership under PostgreSQL RLS and sets transaction-local database context.
5. Refresh rotates the opaque token, revokes the previous record, and preserves validated scope.
6. Logout revokes the stored hash and deletes the cookie. Password reset revokes all active refresh tokens.

## RBAC

`roles` and `permissions` are global configurable definitions. `role_permissions` maps capabilities to roles. `user_roles` is tenant-owned, protected by EF filters and forced RLS, so the same user can hold different roles in different tenants. Authorization reads permission codes from records; application code does not use role-name checks.

Seeded roles: SaaS Admin, Shop Owner, Shop Manager, Cashier, Sales Staff, and Inventory Manager. Seeded permissions cover dashboard, customer, product, pricing, order, bulk order, invoice, payment, return, inventory, user, shop-settings, shop (`shops.view`, `shops.manage`), and reporting operations. See [shop-management.md](shop-management.md#permissions) for the shop permission matrix and [customer-management.md](customer-management.md#permissions) for the customer matrix (`customers.view/create/update/delete/import/export/credit.manage`), and [product-catalogue.md](product-catalogue.md#permissions) for the catalogue matrix (`products.view/create/update/delete`, `products.categories.manage`, `products.attributes.manage`, `products.images.manage`), and [product-variants-skus.md](product-variants-skus.md#permissions) for variants, SKUs, units and packaging (`products.variants.view/manage`, `products.skus.view/manage`, `products.units.manage`, `products.packaging.manage`), and [pricing.md](pricing.md#permissions) for pricing (`pricing.view`, `pricing.manage`, `pricing.history.view`, `pricing.bulk_update`, `pricing.import`, `pricing.export`), and [customer-pricing.md](customer-pricing.md#permissions) for customer pricing (`customer_pricing.view`, `customer_pricing.manage`, `customer_type_pricing.manage`, `customer_price_list.assign`, `customer_pricing.history.view`, `pricing.override`), and [invoices-payments.md](invoices-payments.md#permissions) for billing (`invoices.view`, `invoices.create`, `invoices.cancel`, `invoices.numbering.manage`, `payments.view`, `payments.record`, `payments.reverse`, `payment_methods.manage`). Cashiers can issue invoices and record payments but cannot cancel invoices, reverse payments, or change numbering and payment methods. See [sales-returns.md](sales-returns.md#permissions) for returns (`returns.view`, `returns.create`, `returns.approve`, `returns.resolve`, `customer_credit.view`, `customer_credit.apply`). Cashiers and sales staff can raise returns, but only owners and managers approve and settle them. Cashiers can also view and apply customer credit.

Inventory codes (`inventory.view`, `inventory.manage`, `inventory.stock_in`, `inventory.adjust`, `inventory.adjustments.approve`, `inventory.transfer`, `inventory.valuation.view`) and their role mapping are listed in [inventory.md](inventory.md#permissions).

Reporting codes (`dashboard.access`, `reports.access`, `reports.export`) are described in [reports.md](reports.md#api). Each report also needs the view permission of the data it shows, and each dashboard section follows its own view permission. Cashiers and sales staff see the dashboard but not reports; the inventory manager sees only inventory reports.

## Staff management

Owners (`users.manage`) manage who can sign in to the business on the **Business → Staff** screen (`/staff`):

| Method and path | Purpose |
|---|---|
| `GET /api/v1/staff` | Members of the current business, with role and status |
| `GET /api/v1/staff/roles` | Roles that can be given (every seeded role except SaaS Admin) |
| `POST /api/v1/staff` | Add a person with a role. A new email needs an initial password (at least 10 characters). An email that already has a sign-in is linked and keeps its password. `409 already_member` if they are already active. |
| `PUT /api/v1/staff/{userId}/role` | Change the role (one role per business) |
| `PUT /api/v1/staff/{userId}/status` | Deactivate or reactivate the membership |

**Deactivation**
- It affects this business only: the person's refresh tokens for it are revoked, and their next request is refused with `401`.
- Their sign-in keeps working for any other business they belong to.

**Refusals (`409`)**
- Nobody can change or deactivate their own membership (`own_account`).
- The business always keeps at least one active owner (`last_owner`).
- An inactive member must be reactivated before their role can change (`member_inactive`).

**Choosing a business**
- `select-tenant` and the business list read each business and its shops inside that business's own tenant context, and only after confirming the membership.
- Before this fix, row-level security hid every shop from a non-superuser database role, so choosing a business failed.

Route guards accept one or more codes: `permissionGuard(a, b)` allows navigation when the user holds any of them.

Services check permissions with `PermissionGuard`. A missing permission returns `403 Forbidden`, which the client does not treat as an expired session. `401` is reserved for authentication and membership failures.

The active shop is the token's `shop_id` claim. `TenantResolutionMiddleware` uses it when the shop is active in the token's tenant, and otherwise falls back to the tenant's default shop.

## Endpoints

| Method | Endpoint | Access |
| --- | --- | --- |
| POST | `/api/v1/auth/register` | Anonymous |
| POST | `/api/v1/auth/login` | Anonymous, rate limited |
| POST | `/api/v1/auth/verify-email` | Anonymous token |
| POST | `/api/v1/auth/refresh` | Refresh cookie |
| POST | `/api/v1/auth/logout` | Authenticated |
| POST | `/api/v1/auth/select-tenant` | Authenticated |
| POST | `/api/v1/auth/select-shop` | Tenant scoped |
| GET | `/api/v1/auth/me` | Authenticated |
| GET | `/api/v1/auth/permissions` | Tenant scoped |
| POST | `/api/v1/auth/forgot-password` | Anonymous |
| POST | `/api/v1/auth/reset-password` | Anonymous token |
| POST | `/api/v1/auth/change-password` | Authenticated |
| PUT | `/api/v1/users/{userId}/activation` | `users.manage` permission |

## Data Model

```mermaid
erDiagram
  USERS ||--o{ REFRESH_TOKENS : owns
  USERS ||--o{ PASSWORD_RESET_TOKENS : owns
  USERS ||--o{ EMAIL_VERIFICATION_TOKENS : owns
  USERS ||--o{ USER_ROLES : assigned
  TENANTS ||--o{ USER_ROLES : scopes
  ROLES ||--o{ USER_ROLES : grants
  ROLES ||--o{ ROLE_PERMISSIONS : contains
  PERMISSIONS ||--o{ ROLE_PERMISSIONS : maps
```

## Local Validation

Set the JWT variables from `.env.example`, apply migrations, then run:

```powershell
dotnet test backend/tests/Vyapar.Infrastructure.IntegrationTests
npm --prefix frontend test -- --watch=false
npm --prefix frontend run build
```

