# Deployment and Operations

This guide covers running Vyapar locally, deploying it to staging and production, and operating it.

## 1. Architecture in production

```
            Internet (HTTPS 443)
                   │
              ┌────▼────┐   automatic Let's Encrypt certificates, HTTP→HTTPS, HSTS, compression
              │  caddy  │
              └┬──────┬─┘
   /api /health│      │ everything else
     /media    │      │
          ┌────▼─┐  ┌─▼────┐
          │ api  │  │ web  │  nginx serving the Angular PWA (CSP, cache rules)
          └┬──┬──┘  └──────┘
           │  │
   ┌───────┘  └──────────┐
┌──▼───────┐  ┌──────┐  ┌▼──────┐   ┌────────┐   ┌──────────────┐
│PostgreSQL│  │Redis │  │worker │   │ backup │   │ S3 bucket    │
└──────────┘  └──────┘  └───────┘   └────────┘   │ (files, and  │
                                                 │ offsite dumps)│
                                                 └──────────────┘
```

| Image | Built from | Purpose |
|---|---|---|
| `vyapar-api` | `backend/Dockerfile`, target `api` | REST API on port 8080, non-root user |
| `vyapar-worker` | `backend/Dockerfile`, target `worker` | outbox, notifications, scheduled jobs |
| `vyapar-migrations` | `backend/Dockerfile`, target `migrations` | one-off job: backup, apply migrations, refresh grants |
| `vyapar-web` | `frontend/Dockerfile` | Angular PWA on nginx, port 8080 |
| `vyapar-backup` | `deploy/backup/Dockerfile` | scheduled `pg_dump`, retention, optional offsite copy |

Every image is built from the repository root (`docker build -f <Dockerfile> .`). No image contains configuration or a secret; everything is supplied through environment variables at run time.

Two database roles are used:
- **The owner role** (`PG_OWNER_USER`) owns the schema. It runs migrations and backups.
- **The application role** (`VYAPAR_APP_DB_USER`) is used by the API and the worker. It is not a superuser, does not have BYPASSRLS, and cannot run DDL, so PostgreSQL row-level security enforces tenant isolation.
  - Outside Development, the API and the worker **refuse to start** if they connect with a role that bypasses RLS.
  - The role is created and kept up to date by `database/roles/create-app-role.sql`, which the migrations job runs.

## 2. Local development

See [development-setup.md](development-setup.md) for the full guide. In short:

```powershell
docker compose up -d                    # PostgreSQL and Redis
cd backend; dotnet build; dotnet run --project src/Vyapar.Api --launch-profile http
dotnet run --project src/Vyapar.Worker  # second terminal
cd frontend; npm install; npm start     # http://localhost:4200
```

**Tests:**
- Backend: `cd backend; dotnet test`. Needs PostgreSQL on port 55432 (`VYAPAR_TEST_POSTGRES_PORT` overrides it).
- S3 tests run only when an S3-compatible server is available. Start one with `docker run -p 59000:9000 -e MINIO_ROOT_USER=vyapartest -e MINIO_ROOT_PASSWORD=vyapar-test-secret-1 minio/minio server /data`, then set `VYAPAR_TEST_S3_ENDPOINT=http://localhost:59000`.
- Frontend: `cd frontend; npx ng test --watch=false`.

Locally the API connects as the PostgreSQL superuser, which **bypasses RLS**. The integration tests instead connect as a non-superuser role (`vyapar_app_test`), as production does.

## 3. Environment configuration

Each environment has one env file. Start from `deploy/env/production.env.example`.
- **On the server:** `deploy/env/<env>.env`, readable only by the deploy user. `deploy/env/*.env` is git-ignored.
- **In CI:** the environment secret `ENV_FILE`. The pipeline writes it to the server for each release.

| Variable | Used by | Notes |
|---|---|---|
| `VYAPAR_DOMAIN`, `ACME_EMAIL` | caddy, api | public host name; e-mail for certificate notices |
| `VYAPAR_VERSION`, `REGISTRY` | compose | image tag (`sha-<commit>`) and registry; set by the pipeline |
| `PGHOST`, `PGPORT`, `PGDATABASE`, `PG_SSL_MODE` | all | `PG_SSL_MODE=Require` for managed databases |
| `PG_OWNER_USER`, `PG_OWNER_PASSWORD` | migrate, backup, bundled postgres | **secret** |
| `VYAPAR_APP_DB_USER`, `VYAPAR_APP_DB_PASSWORD` | api, worker, migrate | **secret**; never the owner |
| `REDIS_PASSWORD` or `REDIS_CONFIGURATION` | api, worker | **secret** |
| `JWT_SIGNING_KEY` | api | **secret**; at least 32 random characters (`openssl rand -base64 48`) |
| `FILE_STORAGE_PROVIDER`, `S3_*` | api, worker | see section 8 |
| `EMAIL_*`, `SMTP_*` | api, worker | needed for password reset and verification e-mails |
| `PUSH_PROVIDER`, `FCM_*` | api, worker | see section 9 |
| `BACKUP_*` | backup | see section 10 |
| `MEDIA_ORIGIN` | web | only if images are served from a CDN origin (added to the CSP) |

The compose file maps these variables to the .NET settings (`ConnectionStrings__VyaparDatabase`, `Jwt__SigningKey`, `FileStorage__S3__*` and so on).

**Start-up safety checks** (API, outside Development). The API refuses to start, with a clear message, when:
- the JWT key is missing, too short, or a sample value;
- the database password is a sample value;
- CORS origins are not explicit `https://` origins;
- `AllowedHosts` is `*`;
- SMTP is on without an `https://` `App:PublicUrl`;
- the database role bypasses row-level security.

The compose file already sets `AllowedHosts`, `Cors__AllowedOrigins__0`, `App__PublicUrl` and the reverse-proxy settings from `VYAPAR_DOMAIN`.

**Other security settings** (optional; defaults shown):
- `Security__LoginPerMinute=10` (per IP)
- `Security__AuthPerMinute=30` (register, refresh, password reset; per IP)
- `Security__ApiPerMinute=1200` (per user)
- `Security__BehindReverseProxy=true` and `Security__TrustedProxies__0=172.28.0.0/16` are set by the compose file.

## 4. Server preparation (staging and production)

1. Use a Linux host (for example Ubuntu 24.04) with Docker Engine and the compose plugin.
   - Open ports 80 and 443 only.
   - Point a DNS `A`/`AAAA` record for `VYAPAR_DOMAIN` at the host.
2. Create a deploy user in the `docker` group and install the CI public key in its `authorized_keys`.
3. Decide on the database:
   - **Managed PostgreSQL 16+** (recommended for production): create the database and the owner role, set `PGHOST` and `PG_SSL_MODE=Require`, and leave out the `bundled-db` profile.
   - **Bundled:** add `--profile bundled-db`. Data lives in the `postgres-data` volume, so back up the host disk as well.
4. Create the S3 bucket (private, with versioning on) and the backup bucket, with a lifecycle rule (for example, keep 90 days).
5. In GitHub (Settings → Environments), create `staging` and `production`:
   - add the secrets `DEPLOY_HOST`, `DEPLOY_USER`, `DEPLOY_SSH_KEY`, `DEPLOY_KNOWN_HOSTS` and `ENV_FILE`, and the variable `PUBLIC_URL`;
   - on **production**, add **Required reviewers**. This is the approval gate.

## 5. CI/CD pipeline

| Workflow | Trigger | Steps |
|---|---|---|
| `.github/workflows/ci.yml` | every pull request; called by deploy | restore → build (warnings are errors) → backend tests (PostgreSQL and MinIO services) → pending-model check → idempotent migration script plus a destructive-statement warning → frontend tests → production build (bundle budgets) → security checks (vulnerable NuGet and npm packages, gitleaks secret scan) → Docker builds → Trivy image scan |
| `.github/workflows/deploy.yml` | push to `main`, or manual | CI → publish the images to GHCR (`sha-<commit>`) → **staging** (automatic) → health checks → **production**, only when run manually with *deploy_production* ticked **and** approved by a required reviewer |

The deploy step (`.github/actions/compose-deploy`):
1. copies the compose file and the Caddyfile;
2. writes the env file with the release version;
3. `docker compose pull`;
4. `run --rm migrate`, which takes a backup first;
5. `up -d`;
6. prunes old images.

`deploy/health-check.sh` then checks:
- `/health/live`, `/health/ready`, the app, the manifest;
- an unauthenticated `/api/v1/auth/me` returns 401;
- the HSTS and CSP headers are present.

## 6. Staging deployment

Automatic on every merge to `main`. To deploy by hand from a workstation:

```bash
cd ~/vyapar-staging
docker compose --env-file env/app.env pull
docker compose --env-file env/app.env --profile jobs run --rm migrate
docker compose --env-file env/app.env up -d
bash deploy/health-check.sh https://staging.example.com
```

## 7. Production deployment

1. Confirm that staging runs the same commit and passed its health checks.
2. Review the migration script artifact from CI (`backend-test-results/migrations.sql`). If CI warned about **destructive statements**, get explicit approval and plan a backup and restore point first.
3. Actions → Deploy → *Run workflow* on `main`, with **deploy_production** ticked.
4. A required reviewer approves the `production` environment.
5. The pipeline backs up, migrates, starts the new version and runs the health checks.
6. Watch the logs and error rate for 15 minutes:
   ```bash
   docker compose logs -f api worker | grep '"LogLevel":"Error"'
   ```

**Rolling back the application:** re-run the deploy workflow for the previous commit. Images are immutable and tagged by commit. Migrations are additive by convention, so the previous version runs against the newer schema.

## 8. Database migrations

- Migrations are EF Core migrations in `backend/src/Vyapar.Infrastructure/Persistence/Migrations`.
- They are applied by the `vyapar-migrations` image (an EF migrations bundle) running as the **owner** role. The application role cannot change the schema.
- Before applying, the job writes `pre-migrate-<time>.dump` to the `backups` volume.
- Afterwards the job re-runs `create-app-role.sql`, so new tables are usable by the application role. Default privileges are also set.
- CI publishes an idempotent SQL script for review, and fails if the model has changes without a migration.

**Rules:**
- **Never** run a destructive migration (drop a table or column, truncate, delete data) in production without explicit approval.
- Split a destructive change into two releases:
  1. stop using the column, and deploy;
  2. drop the column in a later release, after a verified backup.
- **Rollback strategy:**
  - Prefer **rolling forward** with a corrective migration.
  - Every migration has a `Down` method. The migrations from Prompt 16 onwards were round-tripped (Down, then Up) on both local databases. To revert one, run `dotnet ef database update <PreviousMigration>` from a workstation against the owner connection, inside a maintenance window.
  - If data was changed, restore `pre-migrate-*.dump` (section 10).

## 9. Redis, worker, S3 and Firebase

**Redis**
- Bundled (`--profile bundled-redis`): password-protected, append-only persistence, 256 MB with LRU eviction.
- Managed: set `REDIS_CONFIGURATION` (for example `host:6380,ssl=true,password=...,abortConnect=false`).
- Redis is a cache plus a wake-up signal. If it is down, the API serves from PostgreSQL (circuit breaker) and the worker falls back to polling.

**Worker**
- Runs one or more replicas: `docker compose up -d --scale worker=2`.
- Outbox claims use leases, and scheduled jobs run once per period across all workers.
- Health: `/health/background` on the API, plus heartbeats in `worker_instances`.

**S3 file storage** (`FILE_STORAGE_PROVIDER=S3`):
- Works with AWS S3, Cloudflare R2, MinIO, DigitalOcean Spaces and similar.
- The bucket stays **private**:
  - logos and product images are streamed by the API under `/media/...`, images only;
  - invoices, credit notes and exports (keys under `private/`) are only served through authorized API endpoints;
  - on AWS, objects are encrypted with SSE-S3.
- Settings:
  - `S3_BUCKET` and `S3_REGION`;
  - `S3_SERVICE_URL` and `S3_FORCE_PATH_STYLE=true` for non-AWS stores;
  - `S3_ACCESS_KEY` / `S3_SECRET_KEY`, or none on AWS with an instance role;
  - `S3_KEY_PREFIX` to share a bucket between environments.
- Minimum IAM policy: `s3:GetObject`, `s3:PutObject` and `s3:DeleteObject` on `arn:aws:s3:::<bucket>/*`.
- `FILE_STORAGE_PROVIDER=Local` keeps files in the `app-storage` volume. This is for a single host only.

**Firebase push:** see [pwa-notifications.md](pwa-notifications.md#fcm-configuration). Put the service account JSON in `FCM_SERVICE_ACCOUNT_JSON` (secret) and the web config in `FCM_WEB_*`, then set `PUSH_PROVIDER=Fcm`.

## 10. Backups, restore and retention

**Automatic backups:** the `backup` service runs `backup.sh` daily at 02:00 IST (`BACKUP_SCHEDULE`, cron syntax in UTC). Each run:
1. runs `pg_dump --format=custom`;
2. verifies the dump with `pg_restore --list`;
3. writes a SHA-256 checksum;
4. keeps `BACKUP_RETENTION_DAYS` (14) days locally;
5. copies the dump to `BACKUP_S3_URI` if set. Keep it offsite, in another region or account.

The migrations job also takes a backup before every release.

**Run a backup now:**

```bash
docker compose --env-file env/app.env exec backup backup.sh
```

**Restore** (`restore.sh` refuses to overwrite an existing database unless `--replace` is given):

```bash
# 1. Restore into a NEW database and check it.
docker compose --env-file env/app.env exec backup restore.sh /backups/vyapar-vyapar-<time>.dump vyapar_restore_check
docker compose --env-file env/app.env exec backup psql -d vyapar_restore_check -c "SELECT count(*) FROM orders"
# 2. To replace production: stop api and worker, restore with --replace, re-run migrate (grants), start again.
docker compose --env-file env/app.env stop api worker
docker compose --env-file env/app.env exec backup restore.sh /backups/<file>.dump vyapar --replace
docker compose --env-file env/app.env --profile jobs run --rm migrate
docker compose --env-file env/app.env up -d
```

Test a restore into a scratch database **every month**, and record how long it took (your recovery time).

**Data retention** is enforced by the worker's `cleanup_expired_data` job ([background-processing.md](background-processing.md)):
- processed outbox events, notifications, e-mail logs and job runs are deleted after their configured age (`Worker__Retention__*`);
- expired report exports and temporary files are removed.

**Audit and business records are never deleted automatically:** invoices, payments, credit notes, inventory ledger, price history and order history. GST rules require keeping tax records for at least 8 years; delete them only on a documented legal basis and with approval.

Backups: 14 days on the host, plus the offsite lifecycle (suggested 90 days daily and 12 monthly).

## 11. Logging, monitoring and health

**Logs:** the API, worker and Caddy log JSON to stdout. Ship them to a log store (Loki, CloudWatch, Datadog) through the Docker logging driver.
- Alert on `"LogLevel":"Error"` and `"Critical"`.
- Event ids: 3xxx notifications, 2xxx worker health.

**Health endpoints:**

| Endpoint | Meaning | Use |
|---|---|---|
| `/health/live` | the process is up | container health check |
| `/health/ready` | PostgreSQL and Redis are reachable (503 if not) | load balancer and uptime monitor |
| `/health/background` | a worker heartbeat is recent | uptime monitor; alert if unhealthy for 5 minutes |

**Error monitoring:**
- Every error response carries a `traceId`, which is also in the log line.
- Point an uptime monitor at `/health/ready` and `/health/background`.
- The admin System monitor page shows the outbox backlog and dead letters.

## 12. Troubleshooting

| Symptom | Likely cause and fix |
|---|---|
| API exits at start: "Unsafe configuration…" | A listed setting still has a development value. Fix the env file. |
| API or worker exits: "role … bypasses row-level security" | Connected with the owner or superuser role. Use `VYAPAR_APP_DB_USER`; run `migrate` to create the role. |
| `permission denied for table …` | The application role lacks grants on a new table. Run the migrate job (it re-applies the grants). |
| 502 from Caddy | `docker compose ps`: api or web unhealthy. Check `docker compose logs api`. |
| Certificate not issued | DNS does not point at the host, or port 80 is blocked. Check `docker compose logs caddy`. |
| Users signed out repeatedly | The clock is wrong on the host (JWT lifetime), or `JWT_SIGNING_KEY` changed. Keep the key stable. |
| 429 Too Many Requests | Rate limits. Raise `Security__*PerMinute` if a shared office NAT is legitimate. |
| Images show 404 under `/media` | S3 credentials or bucket are wrong (see the api log), or the key is not an image type. |
| Notifications or e-mails late | `/health/background` unhealthy; worker logs; outbox dead letters on the Background jobs page (retry from there). |
| Push not received | `PUSH_PROVIDER=Fcm` on **both** the API and the worker, the FCM settings are complete, and the site is served over HTTPS. |
| Backups missing | `docker compose logs backup`; check the `BACKUP_SCHEDULE` syntax; disk space on the host. |
| Docker builds fail with "input/output error" | The Docker disk is full. Free space and restart Docker. |
