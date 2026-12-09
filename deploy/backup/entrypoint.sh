#!/bin/sh
# Installs the backup schedule (BACKUP_SCHEDULE, cron syntax, UTC; default 20:30 UTC = 02:00 IST) and runs crond.
set -eu
schedule="${BACKUP_SCHEDULE:-30 20 * * *}"
env | grep -E '^(PG|BACKUP_|AWS_)' | sed 's/^/export /; s/=\(.*\)$/="\1"/' > /etc/backup.env
chmod 600 /etc/backup.env
echo "${schedule} . /etc/backup.env && /usr/local/bin/backup.sh >> /proc/1/fd/1 2>&1" > /etc/crontabs/root
echo "Backups scheduled: ${schedule} (UTC). Run now with: docker compose exec backup backup.sh"
exec crond -f -l 8
