#!/bin/sh
# Restores a backup into a database. Refuses to overwrite an existing database unless told to.
#   restore.sh <file.dump> <target_database> [--replace]
# Typical use: restore into a NEW database (e.g. vyapar_restore_check), verify, then switch the connection
# strings, or rename databases during a maintenance window. Connection settings come from PG* variables.
set -eu
file="${1:?usage: restore.sh <file.dump> <target_database> [--replace]}"
target="${2:?usage: restore.sh <file.dump> <target_database> [--replace]}"
replace="${3:-}"

[ -f "${file}.sha256" ] && sha256sum -c "${file}.sha256"
pg_restore --list "${file}" > /dev/null

exists="$(psql -d postgres -Atc "SELECT 1 FROM pg_database WHERE datname = '${target}'")"
if [ "${exists}" = "1" ]; then
  if [ "${replace}" != "--replace" ]; then
    echo "Database ${target} exists. Restore into a new name, or pass --replace after stopping api and worker." >&2
    exit 2
  fi
  psql -d postgres -v ON_ERROR_STOP=1 -c "DROP DATABASE \"${target}\" WITH (FORCE)"
fi
psql -d postgres -v ON_ERROR_STOP=1 -c "CREATE DATABASE \"${target}\""
pg_restore --no-owner --role="${PGUSER}" --exit-on-error -d "${target}" "${file}"
echo "Restored ${file} into ${target}. Re-run the migrations job (it re-applies the application role grants)."
