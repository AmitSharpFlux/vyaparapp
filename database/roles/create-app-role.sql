-- Creates (or updates) the runtime role the API and the worker connect as.
--
-- Tenant isolation relies on PostgreSQL row-level security. The owner role that runs migrations, and any
-- superuser, bypass it, so the applications must use this separate role: no superuser, no BYPASSRLS, no DDL.
-- The API and the worker refuse to start outside Development when connected with a role that bypasses RLS.
--
-- Run as the owner role (the one that runs EF migrations), after the migrations, once per environment:
--   psql "host=... dbname=vyapar user=vyapar_owner" \
--        -v app_role=vyapar_app -v app_password="$VYAPAR_APP_DB_PASSWORD" -v owner_role=vyapar_owner \
--        -f database/roles/create-app-role.sql
-- It is idempotent: running it again resets the password and re-applies the grants. ALTER DEFAULT PRIVILEGES
-- makes tables created by later migrations usable by the role without running this again.
\set ON_ERROR_STOP on

SELECT format('CREATE ROLE %I LOGIN PASSWORD %L NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE NOINHERIT', :'app_role', :'app_password')
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = :'app_role') \gexec

SELECT format('ALTER ROLE %I WITH LOGIN PASSWORD %L NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE', :'app_role', :'app_password') \gexec

SELECT format('GRANT CONNECT ON DATABASE %I TO %I', current_database(), :'app_role') \gexec
SELECT format('GRANT USAGE ON SCHEMA public TO %I', :'app_role') \gexec
SELECT format('GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO %I', :'app_role') \gexec
SELECT format('GRANT USAGE, SELECT, UPDATE ON ALL SEQUENCES IN SCHEMA public TO %I', :'app_role') \gexec
SELECT format('GRANT EXECUTE ON ALL FUNCTIONS IN SCHEMA public TO %I', :'app_role') \gexec

-- The migrations history is read-only for the application.
SELECT format('REVOKE INSERT, UPDATE, DELETE ON TABLE "__EFMigrationsHistory" FROM %I', :'app_role')
WHERE to_regclass('public."__EFMigrationsHistory"') IS NOT NULL \gexec

SELECT format('ALTER DEFAULT PRIVILEGES FOR ROLE %I IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO %I', :'owner_role', :'app_role') \gexec
SELECT format('ALTER DEFAULT PRIVILEGES FOR ROLE %I IN SCHEMA public GRANT USAGE, SELECT, UPDATE ON SEQUENCES TO %I', :'owner_role', :'app_role') \gexec
SELECT format('ALTER DEFAULT PRIVILEGES FOR ROLE %I IN SCHEMA public GRANT EXECUTE ON FUNCTIONS TO %I', :'owner_role', :'app_role') \gexec

-- Report what the role can do, so the operator can confirm it.
SELECT rolname AS role, rolsuper AS superuser, rolbypassrls AS bypasses_rls, rolcreaterole AS can_create_roles
FROM pg_roles WHERE rolname = :'app_role';
