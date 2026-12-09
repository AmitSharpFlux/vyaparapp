# Scheduled PostgreSQL backups: pg_dump (custom format) to a volume, pruned by age, optionally copied to S3.
FROM postgres:18-alpine
RUN apk add --no-cache aws-cli tini
COPY deploy/backup/backup.sh deploy/backup/restore.sh deploy/backup/entrypoint.sh /usr/local/bin/
RUN chmod +x /usr/local/bin/backup.sh /usr/local/bin/restore.sh /usr/local/bin/entrypoint.sh
ENTRYPOINT ["/sbin/tini", "--", "/usr/local/bin/entrypoint.sh"]
