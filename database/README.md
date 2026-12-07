# Database

PostgreSQL is the authoritative Vyapar data store. EF Core migrations are owned by `backend/src/Vyapar.Infrastructure/Persistence/Migrations` when business entities are introduced.

No business tables or seed data are created in Prompt 02. Database objects use `snake_case`, meaningful plural table names, and explicit constraints as documented in `documentation/database-conventions.md`.
