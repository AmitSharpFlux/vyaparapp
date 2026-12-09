#!/usr/bin/env bash
# Applies EF Core migrations, then (re)creates the application role and its grants.
#
# Runs as the database OWNER role (never the application role). Required environment:
#   PGHOST, PGPORT (default 5432), PGDATABASE, PGUSER, PGPASSWORD   owner connection (migrations, grants)
#   VYAPAR_APP_DB_USER, VYAPAR_APP_DB_PASSWORD                      runtime role used by API and worker
# Optional:
#   BACKUP_BEFORE_MIGRATE=true   pg_dump to /backups before applying (default true)
#   PGSSLMODE=require            for managed databases
set -euo pipefail

: "${PGHOST:?PGHOST is required}" "${PGDATABASE:?PGDATABASE is required}" "${PGUSER:?PGUSER is required}" "${PGPASSWORD:?PGPASSWORD is required}"
: "${VYAPAR_APP_DB_USER:?VYAPAR_APP_DB_USER is required}" "${VYAPAR_APP_DB_PASSWORD:?VYAPAR_APP_DB_PASSWORD is required}"
export PGPORT="${PGPORT:-5432}"

echo "Waiting for PostgreSQL at ${PGHOST}:${PGPORT}..."
for _ in $(seq 1 60); do pg_isready -q && break; sleep 2; done
pg_isready -q || { echo "PostgreSQL is not reachable." >&2; exit 1; }

if [ "${BACKUP_BEFORE_MIGRATE:-true}" = "true" ] && [ -d /backups ]; then
  file="/backups/pre-migrate-$(date -u +%Y%m%dT%H%M%SZ).dump"
  echo "Backing up to ${file} before migrating..."
  pg_dump --format=custom --no-owner --file="${file}"
fi

ssl=""
[ -n "${PGSSLMODE:-}" ] && ssl=";SSL Mode=${PGSSLMODE}"
connection="Host=${PGHOST};Port=${PGPORT};Database=${PGDATABASE};Username=${PGUSER};Password=${PGPASSWORD}${ssl}"

echo "Applying migrations..."
./efbundle --connection "${connection}"

echo "Ensuring application role ${VYAPAR_APP_DB_USER}..."
psql -v ON_ERROR_STOP=1 -v app_role="${VYAPAR_APP_DB_USER}" -v app_password="${VYAPAR_APP_DB_PASSWORD}" -v owner_role="${PGUSER}" \
     -f ./create-app-role.sql >/dev/null
echo "Migrations applied and grants refreshed."
