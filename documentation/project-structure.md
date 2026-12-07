# Project Structure

The solution uses functionality-first folders within each deployable project. Technical infrastructure remains isolated in the Infrastructure project.

```text
VyaparApp/
  backend/
    Vyapar.sln
    src/
      Vyapar.Api/
        Modules/
          SystemHealth/
          Customers/
          Products/
          Pricing/
          Orders/
          Fulfillment/
          Billing/
          Payments/
          Returns/
        Middleware/
        Program.cs
      Vyapar.Application/
        Caching/
      Vyapar.Domain/
      Vyapar.Infrastructure/
        Caching/
        Configuration/
        HealthChecks/
        Persistence/
      Vyapar.Worker/
        BackgroundJobs/
          SystemHealth/
        Program.cs
  frontend/
    src/app/
      core/
        auth/
        guards/
        interceptors/
        services/
      features/
        dashboard/
        customers/
        products/
        categories/
        pricing/
        orders/
        fulfillment/
        billing/
        payments/
        returns/
        inventory/
        reports/
      shared/
        layout/
      app.routes.ts
  database/
  documentation/
  infrastructure/
```

## Backend Module Shape

Add files only when implementing a capability. A populated API module follows this pattern:

```text
Modules/Customers/
  CustomerController.cs
  CustomerService.cs
  CustomerRepository.cs
  CustomerValidator.cs
  DTOs/
    CreateCustomerRequest.cs
    UpdateCustomerRequest.cs
    CustomerResponse.cs
```

Cross-project business code should use the same functionality name in Application, Domain, and Infrastructure when those layers become necessary. Do not create generic controller, service, repository, or helper buckets.

## Ownership

- `Vyapar.Api`: HTTP endpoints, request/response DTOs, validation, and composition.
- `Vyapar.Application`: workflows and technology-independent interfaces, grouped by functionality when introduced.
- `Vyapar.Domain`: business entities, value objects, and invariants, grouped by functionality.
- `Vyapar.Infrastructure`: PostgreSQL, Redis, and external integration implementations.
- `Vyapar.Worker`: functionality-named background jobs; reusable workflows remain in Application.
- Angular `features`: lazy business capabilities; `core`: singleton platform concerns; `shared`: reusable presentation.
