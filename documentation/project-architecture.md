# Vyapar Project Architecture

Vyapar starts as a modular monolith with two .NET hosts and an Angular PWA. PostgreSQL is authoritative. Redis is an optional performance dependency and its failure does not prevent normal uncached API operations.

## Runtime Components

```mermaid
flowchart LR
    Web[Angular PWA] --> Api[Vyapar.Api]
    Api --> PostgreSQL[(PostgreSQL)]
    Api -. optional cache .-> Redis[(Redis)]
    Worker[Vyapar.Worker] --> PostgreSQL
    Worker -. optional coordination .-> Redis
```

- `Vyapar.Api` owns HTTP endpoints, request validation, Swagger, CORS, errors, and health endpoints.
- `Vyapar.Application` owns use cases, DTOs, validators, and application interfaces.
- `Vyapar.Domain` owns entities, value objects, enums, and domain rules.
- `Vyapar.Infrastructure` owns EF Core, PostgreSQL, Redis, file/integration implementations, and health checks.
- `Vyapar.Worker` hosts durable background processors and dependency monitoring.
- `vyapar-web` is a standalone-component Angular PWA organized by feature.

## Dependency Direction

```text
Api -> Application -> Domain
Api -> Infrastructure -> Application + Domain
Worker -> Application + Infrastructure
```

The SaaS foundation includes tenants, users, memberships, shops, tenant context, and PostgreSQL RLS. Authentication handlers and all sales-domain modules remain deferred. The detailed approved domain architecture remains in `docs/architecture.md`.

## Reliability Baseline

- PostgreSQL and Redis have independent health checks.
- Redis reports `Degraded` when unavailable and cache operations fail safely.
- API errors use problem details and structured JSON logging.
- Worker shutdown honors cancellation and a 30-second shutdown window.
- Configuration is environment-aware and secrets are supplied outside source control.

