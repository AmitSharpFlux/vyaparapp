#!/bin/sh
# One backup run. Environment:
#   PGHOST PGPORT PGDATABASE PGUSER PGPASSWORD   a role that can read everything (the owner role)
#   BACKUP_DIR (default /backups)  BACKUP_RETENTION_DAYS (default 14)
#   BACKUP_S3_URI (optional, e.g. s3://vyapar-backups/production)  + AWS_ACCESS_KEY_ID / AWS_SECRET_ACCESS_KEY /
#   AWS_DEFAULT_REGION, and AWS_ENDPOINT_URL for S3-compatible stores. BACKUP_S3_RETENTION is managed with a
#   bucket lifecycle rule, not here.
set -eu
dir="${BACKUP_DIR:-/backups}"
keep="${BACKUP_RETENTION_DAYS:-14}"
stamp="$(date -u +%Y%m%dT%H%M%SZ)"
file="${dir}/vyapar-${PGDATABASE}-${stamp}.dump"
mkdir -p "${dir}"

echo "{\"event\":\"backup_started\",\"file\":\"${file}\"}"
pg_dump --format=custom --compress=9 --no-owner --file="${file}.partial"
# A backup that cannot be listed is not a backup.
pg_restore --list "${file}.partial" > /dev/null
mv "${file}.partial" "${file}"
sha256sum "${file}" > "${file}.sha256"
size="$(du -h "${file}" | cut -f1)"

if [ -n "${BACKUP_S3_URI:-}" ]; then
  aws s3 cp "${file}" "${BACKUP_S3_URI}/" --only-show-errors
  aws s3 cp "${file}.sha256" "${BACKUP_S3_URI}/" --only-show-errors
fi

find "${dir}" -name 'vyapar-*.dump*' -type f -mtime +"${keep}" -delete
echo "{\"event\":\"backup_completed\",\"file\":\"${file}\",\"size\":\"${size}\",\"offsite\":\"${BACKUP_S3_URI:-none}\"}"
