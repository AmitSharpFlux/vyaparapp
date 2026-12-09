# Prompt 20: Testing, Security, Performance and Production Deployment (Completion Report)

> **Status: mostly complete, with verification steps blocked.** On 9 Dec 2026, part-way through the final steps, the
> developer machine's **C: drive ran out of space (0 GB free)**. Docker Desktop (its 19.8 GB disk image is on C:)
> stopped working, which took down the local test database and MinIO, and `dotnet build` can no longer write its
> NuGet cache. These steps have therefore **not** been run yet: the full backend test suite after the last changes,
> the Docker image builds, and a live run of the production stack. The results below say exactly what ran.

## 1. Completed

**Review.** I reviewed every project, extended the existing architecture and did not duplicate it. These problems were found and fixed:
- **Rate limiting:** the sign-in limit was global for all users.
- **Refresh tokens:** reuse of a stolen token was not detected, and refresh ignored deactivated users and lost memberships.
- **Password change:** it did not sign out other sessions.
- **Account e-mails:** verification and reset e-mails were **never sent**; the tokens went only to the debug log.
- **Database role:** the API could run as a superuser, which bypasses RLS.
- **Frontend sessions:** parallel token refreshes signed people out.
- **Headers and proxy:** there were no security headers and no reverse-proxy support.
- **S3 storage** was missing.
- **Production CSP:** it would have blocked the PDF previews.
- **Password reset page:** expired links failed silently.

**Security.** See [security-audit.md](security-audit.md): 24 findings, of which 12 were fixed, 8 were already sound, and 4 are open decisions.

**Infrastructure:**
- `backend/Dockerfile` with three targets (api, worker, migrations bundle), all running as non-root;
- `frontend/Dockerfile` (nginx with strict CSP and cache rules);
- `deploy/docker-compose.prod.yml`:
  - Caddy with automatic HTTPS;
  - read-only containers;
  - optional bundled PostgreSQL and Redis;
  - a migrations job;
  - a backup service;
- `deploy/backup` (scheduled `pg_dump`, verification, checksum, retention, offsite S3 copy, and a restore script that refuses to overwrite by default);
- `database/roles/create-app-role.sql`;
- the env template, health-check script and gitleaks configuration.

**CI/CD:**
- `ci.yml`:
  - build and tests, with PostgreSQL and MinIO services;
  - a pending-model check;
  - a reviewable migration script plus a destructive-statement warning;
  - frontend tests and build;
  - vulnerable-package checks, secret scan, image build and Trivy scan.
- `deploy.yml`:
  - CI → publish to GHCR → staging (automatic) → health checks → production.
  - Production runs **only** when started manually **and** approved through a protected environment.

**Documentation:**
- [deployment.md](deployment.md): local setup, staging, production, migrations and rollback, environment variables, Redis, worker, S3, Firebase, backup and restore, retention, monitoring, troubleshooting;
- [security-audit.md](security-audit.md);
- fixes to [pwa-notifications.md](pwa-notifications.md).

## 2. Test results (only what actually ran)

| Suite | Result | When |
|---|---|---|
| Backend, full suite | **215/215 passed** | at the end of Prompt 19, before the Prompt 20 changes |
| Backend, new `SecurityHardeningTests` | **8/8 passed** | after the security changes |
| Backend, new `S3StorageTests` (against MinIO) | **2/2 passed** | after the S3 provider was added |
| Backend, new `EndToEndWorkflowTests` (workflows A–F) | **3/3 passed** | after all backend code changes |
| Backend, full suite after the Prompt 20 changes | **not run**: blocked by the disk problem | |
| Frontend, full suite | **120/120 passed** (5 new) | after all frontend changes |
| Frontend production build | clean; initial bundle 353 kB (96 kB transferred); **no inline scripts** | after the CSP change |
| Docker image builds | **failed**: Docker reported I/O errors because C: is full | |
| Role script | ran twice on a copy of the schema: idempotent; the role reads under RLS and cannot write migration history | |
| Compose file | `docker compose config` valid | |

The full backend suite after the Prompt 20 changes has not run. The new suites above passed against the final backend code: no backend code changed after the workflow tests passed. Even so, the full run must be repeated before release.

**End-to-end workflows** (`EndToEndWorkflowTests`), all through the public API and the worker's outbox dispatcher:
- **A, C, D, F:**
  - opening stock and a purchase;
  - an order by sales staff: price 100, 5% GST split into CGST and SGST, total 420;
  - confirmation reserves stock and collection deducts it;
  - invoice, then the cashier's payment, so the invoice and order show paid;
  - the outbox and worker deliver the in-app notification, push to the registered device and an e-mail;
  - the actor is not notified;
  - a return is raised, approved and refunded; the credit note is created and the stock goes back;
  - the return-decision notification is delivered.
- **B:**
  - a bulk order with the price locked at confirmation (a later price change is ignored);
  - partial collection of 4 leaves 6 remaining and is invoiced at 420;
  - the final 6 are invoiced at 630, the order completes, and a further invoice is refused.
- **E:**
  - sign-up through `/auth/register` sends a verification token;
  - business and shop creation, then a second shop;
  - inviting an existing user and changing their role (their permissions change at once);
  - isolation by id, in lists and on writes;
  - membership deactivation;
  - PostgreSQL returns 0 of the other business's rows under RLS.

## 3. Performance findings

- **Indexes:** all 168 foreign keys have a supporting index. The only frequent sequential scans are on tables of about 200 rows, where the planner is right to use them.
- **API timings** (live API, local data, 8 calls each): median **7–38 ms** across customers, SKUs (with search), orders, invoices, payments, stock, notifications, dashboard, reports and price lists. The higher maximums were first-call warm-up.
- Lists are paginated on the server; large report exports already run in the background (Prompt 17).
- **Angular:** the initial bundle is 353 kB (96 kB over the network). Every feature, Firebase and the extra languages are lazy-loaded, and list images load lazily.
- **Not done:** load testing with production-scale data (for example 100k orders). Run it on staging before launch.

## 4. Database migrations

- No new migration in Prompt 20; the latest is `20261209052233_AddPwaNotifications`, applied to both local databases. CI now fails if the model changes without a migration.
- Production migrations run through the migrations image: a backup first, then the EF bundle as the owner role, then grants for the application role.
- Rollback strategy: roll forward, the migrations' `Down` methods, or restore from the pre-migration dump (see [deployment.md](deployment.md#8-database-migrations)).

## 5. Deployment instructions and environment variables

See [deployment.md](deployment.md) sections 3–7. Required variables:
- `VYAPAR_DOMAIN`, `ACME_EMAIL`;
- `PG*` and the owner credentials;
- `VYAPAR_APP_DB_USER` / `VYAPAR_APP_DB_PASSWORD`;
- `REDIS_PASSWORD`;
- `JWT_SIGNING_KEY`;
- `S3_*`;
- `EMAIL_*` / `SMTP_*`;
- optionally `FCM_*` and `BACKUP_S3_*`.

The template is `deploy/env/production.env.example`.

## 6. Production readiness checklist

- [ ] **Free space on C: and restart Docker Desktop**, then re-run the full backend suite and build all five images.
- [ ] Push to GitHub and confirm that CI is green, including the security scans, which have never run.
- [ ] Create the `staging` and `production` GitHub environments, and add **required reviewers on production**.
- [ ] Provision the host(s), DNS, managed PostgreSQL (recommended), the S3 bucket and the backup bucket.
- [ ] Generate fresh secrets for each environment (JWT key, database passwords, Redis, SMTP).
- [ ] SMTP account; Firebase project, if push is wanted.
- [ ] Deploy to staging; run the health checks; manually test the PDF previews (CSP `frame-src blob:`) and the PWA install.
- [ ] Restore a backup into a scratch database and record how long it takes.
- [ ] Load-test staging with realistic volumes.
- [ ] Decide the open security items (per-account lockout, e-mail verification required).
- [ ] Remove the demo users and data created for local testing (`*@sunitfood.local`, `demo@vyapar.local`) from any database that becomes production. They were only ever created locally.
- [ ] Production deploy: manual run plus approval.

## 7. Known limitations and pending decisions

1. **Verification blocked by disk space** (see the top of this report).
2. **Not every screen is translated:** older screens still show English labels (from Prompt 19).
3. **No per-account lockout or CAPTCHA**; sign-in does not require a verified e-mail.
4. **Offline drafts need an open tab:** the access token stays in `sessionStorage` (from Prompt 19).
5. **Pre-existing build-time vulnerability check:** NuGet audit runs at build (`NU1900` is a warning treated as an error), so builds need network access to nuget.org, or the audit source must be configured offline.
6. **Customer e-mails are English only.**
7. **Announcement permission:** announcements reuse `shop_settings.manage`.
