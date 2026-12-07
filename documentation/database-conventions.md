# Database Conventions

## Naming

- PostgreSQL identifiers use `snake_case`.
- Tables use meaningful plural names such as `customers` and `order_items`.
- Primary keys use `pk_<table>`.
- Foreign keys use `fk_<dependent_table>_<principal_table>_<column>`.
- Indexes use `ix_<table>_<columns>`; unique indexes use `ux_<table>_<columns>`.
- Tenant-owned uniqueness includes `tenant_id` where appropriate.

`PostgreSqlNamingConvention` applies snake case to EF Core metadata. Entity configurations must still give important constraints explicit meaningful names.

### Functionality Table Names

| Functionality | Tables |
| --- | --- |
| Tenant | `tenants`, `tenant_users` |
| Shop | `shops`, `shop_settings` |
| Authentication | `users`, `roles`, `user_roles` |
| Customers | `customers`, `customer_types`, `customer_addresses` |
| Categories | `product_categories` |
| Products | `products`, `product_variants`, `product_skus` |
| Pricing | `price_lists`, `price_list_items`, `price_history` |
| Customer pricing | `customer_price_rules` |
| Orders | `orders`, `order_items` |
| Fulfillment | `fulfillments`, `fulfillment_items` |
| GST | `tax_categories`, `tax_rates`, `invoice_tax_details` |
| Billing | `invoices`, `invoice_items` |
| Payments | `payments`, `payment_allocations` |
| Returns | `sales_returns`, `sales_return_items` |
| Credit notes | `credit_notes`, `credit_note_items` |
| Inventory | `inventory`, `stock_transactions` |

These names are reserved for their owning functionality. New tables must use meaningful plural names rather than generic names.

## Types

- Primary keys: UUID, with UUIDv7 preferred for future entities.
- Time: UTC `timestamptz`.
- Money: `numeric(19,4)`.
- Quantity: `numeric(19,4)` unless a module documents another precision.
- Currency: ISO code, initially `INR`.
- JSON: `jsonb` only for genuinely flexible payloads, not relational business data.

## Migrations

Migrations belong to `Vyapar.Infrastructure/Persistence/Migrations`. No business migration exists yet.

```powershell
dotnet tool install --global dotnet-ef
dotnet ef migrations add MigrationName --project backend/src/Vyapar.Infrastructure --startup-project backend/src/Vyapar.Api --output-dir Persistence/Migrations
dotnet ef database update --project backend/src/Vyapar.Infrastructure --startup-project backend/src/Vyapar.Api
```

Set `ConnectionStrings__VyaparDatabase` before running migrations outside local defaults. Migrations must be reviewed for destructive operations and cross-tenant safety before deployment.
