# Coding Standards

## General

- Prefer clear functionality-based names over generic helpers.
- Keep changes inside the owning feature/module.
- Use dependency injection and explicit interfaces at technology or module boundaries.
- Avoid abstractions that merely wrap a framework without adding behavior.
- Never hardcode tenant identifiers or trust client pricing/tax totals.

## .NET

- Organize HTTP code under `Vyapar.Api/Modules/<Functionality>`; keep each controller, validator, DTO, and HTTP-specific service with its owning module.
- Organize background work under `Vyapar.Worker/BackgroundJobs/<Functionality>`.
- PascalCase for types, methods, and public members; camelCase for parameters and locals.
- Asynchronous methods end in `Async` and accept `CancellationToken` where relevant.
- DTOs describe intent: `CreateCustomerRequest`, `CustomerResponse`.
- API models are not EF Core entities.
- Nullable reference types and recommended analyzers are enabled.
- Structured log templates use named properties; do not interpolate sensitive values.
- Known errors become problem details; unexpected errors are logged centrally.
- Critical state changes use explicit database transactions and idempotency where needed.

## Angular

- Kebab-case filenames and feature-based folders.
- Put business UI under `features/<functionality>` and reusable shell UI under `shared/layout`.
- Reserve `core/auth`, `core/guards`, `core/interceptors`, and `core/services` for application-wide singleton concerns.
- Standalone components and lazy feature routes.
- Services use meaningful names such as `ApiHealthService`.
- Reactive forms are the standard for application forms.
- Backend responses are typed; avoid `any`.
- Keep backend price, tax, permissions, and financial state authoritative.
- Components own presentation; API and state behavior live in feature/core services.

## Naming Restrictions

- Do not introduce names such as `CommonService`, `DataService`, `ManageController`, or `Helper` when the owning functionality can be named.
- Prefer names such as `CustomerPricingService`, `OrderController`, and `InvoiceValidator` that make ownership immediately clear.

## PostgreSQL

- Follow `documentation/database-conventions.md`.
- Use meaningful plural tables, snake-case identifiers, and explicit constraints.
- Preserve finalized financial history through snapshots and compensating records.
- Every tenant-owned query, constraint, cache key, job, and file reference carries tenant context.

## Verification

- Build with warnings treated as errors.
- Add tests with each business capability once business modules begin.
- Validate Redis-unavailable and cross-tenant scenarios explicitly.
- Do not merge generated migrations without reviewing SQL and rollback impact.
