# Caching, Background Worker and Notifications (Prompt 18)

This document covers:
- the Redis cache;
- the transactional outbox and the background worker;
- notifications and e-mail;
- scheduled jobs;
- monitoring and configuration.

## Principles

- **PostgreSQL is the source of truth.** Redis holds only:
  - cache entries, which can be rebuilt;
  - wake-up signals, which are optional.
  Losing Redis never loses work or data.
- **No business logic in the worker.** The worker only hosts loops. Handlers and jobs live in `Vyapar.Infrastructure`. They read business data and publish notifications or do housekeeping. They never post stock, invoices, payments or credit.
- **At-least-once delivery, idempotent effects.** Every event and every notification has a unique key. Processing something twice never doubles its effect.
- **Tenant isolation everywhere.**
  - Cache keys start with the tenant.
  - Background work runs in a scope bound to one tenant and shop, with row-level security, exactly like an API request.
  - Cross-tenant reads go only through narrow SECURITY DEFINER functions that return no business data.
- **The API stays fast.** Requests only write an outbox row in their own transaction. Notifications, e-mails and exports happen afterwards in the worker.

## Redis caching

### What is cached

| Data | Cache key (after the prefix) | Regions | Scope |
|---|---|---|---|
| Category tree | `categories:tree:{includeInactive}` | Catalogue | tenant |
| Product details | `product:{id}` | Catalogue | tenant |
| SKU details | `sku:{id}` | Catalogue | tenant |
| Measurement units | `units:{includeInactive}` | MasterData | tenant |
| Customer types | `customer-types:active` | MasterData | tenant |
| Shop settings | `shop-settings:{shopId}` | Settings | tenant |
| GST rates of a shop | `gst-rates:{shopId}` | Settings | tenant |
| Payment methods | `payment-methods:{includeInactive}` | Settings | shop |
| Price lists (list) | `price-lists:{date}:{filters}` | Pricing | shop |
| Price list (one) | `price-list:{id}:{date}` | Pricing | shop |
| Price resolution (`POST /pricing/resolve`) | `price:list:{list}:{date}:{skus}` | Pricing, Catalogue, Settings | shop |
| Customer prices (`POST /pricing/resolve-customer-price`, without an override) | `price:customer:{customer}:{list}:{date}:{lines}` | Pricing, Catalogue, Settings | shop |
| Dashboard | `report:dashboard:…` (Prompt 17) | per-shop report generation | shop |

Every cached read runs **after** its permission check. The cache only skips the database query; it never skips authorization.

Some data is deliberately **not** cached:
- authentication and authorization data: tokens, sessions, memberships and permissions;
- one-time price overrides;
- the internal pricing used when creating or confirming orders (orders always price from the database);
- searches and paged lists.

### Keys, versions and invalidation

- **Full key:** `{InstanceName}data:{tenant}:{shop|all}:{versionTokens}:{key}`.
  - The tenant always comes first, so one business can never read another's entry.
  - Per-shop entries also carry the shop.
- **Region versions:** each tenant has a version token per region (Catalogue, Pricing, Settings, MasterData), stored at `cache:version:{region}:{tenant}`. A cached entry's key includes the tokens of every region it depends on.
- **Invalidation:** `CacheInvalidationInterceptor` watches SaveChanges.
  - It maps every changed entity to its regions (`CacheRegions.Of`). For example, a `PriceListItem` change touches Pricing, and a `ShopSetting` change touches Settings and Pricing.
  - **After the transaction commits** it bumps those region tokens for the tenant. Old entries become unreachable and expire on their own.
  - On rollback nothing is bumped.
  - Because the bump happens after commit, a reader can never cache uncommitted data under the new version.
- **Dashboard:** keeps its per-shop generation (Prompt 17). It is bumped by the same interceptor.
- **Lifetimes** (`Caching:Minutes`): Catalogue 30, Pricing 10, Settings 30, MasterData 60, Dashboard 5. An entry that spans several regions uses the shortest lifetime.
- **Date-dependent data:** price lists and prices include the pricing date in the key. A new day therefore never serves yesterday's prices.
- **Shared keys:** the API and the worker use the same `Redis:InstanceName` per environment. A change made by either process invalidates the other's reads.

### When Redis is down

`CacheAvailability` is a circuit breaker.
- After a Redis error, Redis is skipped for `Caching:RedisRetryAfterSeconds` (30 by default). One failure costs one timeout, not one per request.
- Reads fall back to PostgreSQL; writes to the cache are dropped.
- The outage is logged once.
- The `/health/ready` check reports Redis as `Degraded`, not `Unhealthy`.
- `Caching:Enabled=false` turns every data cache off, including the dashboard.

## Transactional outbox

### Events

| Event type | Written when | Idempotency key |
|---|---|---|
| `orders.status_changed` | an `order_status_history` row is added | `order-status:{historyId}` |
| `orders.fulfillment_updated` | a fulfillment is created or its status changes | `fulfillment:{id}:{status}` |
| `returns.status_changed` | a sales return approval step is added | `return-approval:{approvalId}` |
| `inventory.low_stock` | available stock crosses its minimum (Prompt 16) | none (one per crossing) |
| `reports.export_requested` | a large report export is queued (Prompt 17) | none |

`OutboxEventInterceptor` adds the order, fulfillment and return events inside the same `SaveChanges`, so they share the business change's database transaction.
- If the transaction rolls back, the event is gone too.
- If it commits, the event is durable, even when Redis or the worker is down.
- `ux_outbox_messages_idempotency` (unique per tenant) prevents the same event from being written twice.
- Payloads are small (ids and statuses). Handlers read current details themselves.

### Lifecycle

```mermaid
stateDiagram-v2
    [*] --> pending: written with the business change
    pending --> processing: outbox_claim (lease)
    failed --> processing: retry time reached
    processing --> processing: lease expired (worker crashed), claimed again
    processing --> processed: handler succeeded (outbox_complete)
    processing --> failed: handler threw (outbox_fail), back-off
    processing --> dead_letter: failed at the attempt limit
    dead_letter --> pending: manual retry (API)
    failed --> pending: manual retry (API)
    processed --> [*]: deleted after retention
```

- **Claim:** `outbox_claim(batch, worker, leaseSeconds, maxAttempts)`.
  - Takes due `pending` and `failed` messages, plus `processing` messages whose lease expired. It uses `FOR UPDATE SKIP LOCKED`, so concurrent loops and worker instances never claim the same message.
  - Each claim sets `status = processing`, `locked_by`, `locked_until` and `last_attempt_at`, and increments `attempts`.
  - A message whose lease expired after its last allowed attempt is dead-lettered instead.
- **Complete:** `outbox_complete(id, worker, durationMs)` returns false when the worker no longer holds the lease (another worker took over). This means a slow worker cannot overwrite the new owner's outcome.
- **Fail:** `outbox_fail(id, worker, error, max, base, cap)` records the error.
  - The next attempt is scheduled after `min(cap, base × 2^(attempt−1))` seconds.
  - At the attempt limit the message becomes `dead_letter`, with `dead_lettered_at` set.
- **History:** messages are kept with their status, attempts, last error, duration and timestamps. Processed ones are deleted after `Worker:Retention:ProcessedOutboxDays`, and dead letters after `DeadLetterOutboxDays`.
- **Restart safety:**
  - A worker that stops mid-message leaves the message in `processing`. Once its lease ends, another worker (or the same one after restart) claims it again.
  - A crash after the handler succeeded but before `outbox_complete` reruns the handler. Handlers are idempotent, so that is harmless.
- **Unknown event types** are completed, with a warning, so they do not block the queue.

### Wake-up signal

After a commit that wrote outbox rows, the API publishes `outbox:signal` on Redis. The channel uses `Redis:ChannelPrefix`, which the API and the worker share.
- The worker subscribes and dispatches at once; without a signal it polls every `Worker:Outbox:PollIntervalSeconds`.
- A lost signal or a Redis outage only adds the poll delay.
- The signal has its own circuit breaker, separate from the cache's.

## Background worker

`Vyapar.Worker` hosts five services:

| Service | What it does |
|---|---|
| `OutboxDispatcherService` | Runs `Worker:Outbox:Concurrency` dispatch loops. Each claims a batch, drains while batches come back full, then waits for the poll interval or a Redis signal. Re-subscribes after Redis returns. |
| `ScheduledJobService` | Every `CheckIntervalSeconds`, runs the scheduled jobs that are due (see below). |
| `WorkerHeartbeatService` | Upserts `worker_instances` every `HeartbeatSeconds` and removes the row on graceful shutdown. |
| `WorkerHealthMonitorService` | Logs PostgreSQL and Redis health every 30 seconds (Prompt 01). |

Handlers and jobs run through `TenantWorkRunner`:
1. It creates a DI scope.
2. It initializes the tenant context for one tenant and shop, as the system user (`00000000-…`).
3. It runs the work in one transaction, so EF filters and RLS apply exactly as in the API.
4. After commit it sends the e-mails that the work queued.

Several worker instances can run side by side: the claims and the job-run rows make them cooperate safely.

## Notifications

`INotificationService.PublishAsync` writes one `notifications` row per recipient and, when e-mail is on, one `email_messages` row per address.
- **Recipients:**
  - active members holding the request's permission codes;
  - plus explicitly named members (for example the order's creator);
  - minus the person who caused the event;
  - inactive users are skipped.
- **Idempotency:** inserts use `ON CONFLICT DO NOTHING` on (tenant, recipient, source key) and (tenant, source key, e-mail), so re-processing never duplicates.

| Category | Raised by | Who receives it | Link |
|---|---|---|---|
| `order_status` | order status changes (not drafts) | the order's creator; holders of `orders.confirm` when it awaits confirmation | `/orders/{id}` or `/orders/bulk/{id}` |
| `bulk_fulfillment` | bulk fulfillment created or status changed | `bulk_orders.manage` and the order's creator | `/orders/bulk/{id}` |
| `return_decision` | return submitted, approved or rejected | `returns.approve` while it waits; then the person who raised it | `/returns/{id}` |
| `low_stock` | stock crosses its minimum; daily summary | `inventory.manage` | `/inventory/low-stock` |
| `payment_reminder` | daily job | `payments.record` (summary). With e-mail on, also **customers** with an e-mail address. | `/invoices?paymentStatus=unpaid` |
| `overdue_invoices` | daily job | `payments.view` | `/invoices?paymentStatus=overdue` |
| `daily_sales_summary` | daily job | `reports.access` | `/dashboard` |
| `report_ready` | large export finished or failed | the person who requested it | `/reports/exports` |
| `payment_received` (Prompt 19) | a payment is recorded (`payments.recorded`) | `payments.view`, except the person who recorded it | `/payments/{id}` |
| `announcement` (Prompt 19) | `POST /notifications/announcements` (needs `shop_settings.manage`; outbox event `notifications.announcement`) | everyone in the shop with `shops.view`, and the sender | the link given, if any |

Since Prompt 19, every notification is also sent as a **push** to the recipient's registered devices, and its text is rendered in the **recipient's language**. See [pwa-notifications.md](pwa-notifications.md).

### Preferences

Preferences are set per shop and category in `notification_preferences`, by people with `shop_settings.manage`.
- Default: in-app on, e-mail off, push on (`push_enabled`, Prompt 19).
- Turning in-app off stops the notification for staff.
- Turning e-mail on also e-mails staff, and, for payment reminders, the customers.

### E-mail delivery

`EmailDeliveryService` sends pending e-mails after the publishing transaction commits.
- Each result is recorded in its own transaction, right after the attempt. A sent e-mail is therefore never sent again, even after a crash.
- A failed send marks the row `failed` and makes the outbox message or job fail, which schedules a retry. Only unsent e-mails are retried, up to `Email:MaxAttempts`.
- **Providers:**
  - `Log` (default; development) writes only the recipient and subject to the log;
  - `Smtp` sends through `Email:Smtp`.

Authentication e-mails (verification, password reset) still use the existing development e-mail service from Prompt 02.

### API

All routes need a signed-in member with a selected shop. People only ever see their own notifications.

| Method | Route | Permission |
|---|---|---|
| GET | `/api/v1/notifications?unreadOnly&page&pageSize` | signed in |
| GET | `/api/v1/notifications/unread-count` | signed in |
| POST | `/api/v1/notifications/{id}/read` | signed in (own only; others get 404) |
| POST | `/api/v1/notifications/read-all` | signed in |
| GET / PUT | `/api/v1/notifications/preferences` | `shop_settings.manage` |
| GET | `/api/v1/notifications/{id}` | signed in (own only) |
| GET | `/api/v1/notifications/push-config` | signed in |
| POST / DELETE | `/api/v1/notifications/push-subscriptions` | signed in (own tokens only) |
| POST | `/api/v1/notifications/announcements` | `shop_settings.manage` |

## Scheduled jobs

| Job | Default schedule | What it does |
|---|---|---|
| `payment-reminders` | daily 09:00 | For each shop, takes invoices with an outstanding amount that are due within `Worker:Reminders:DueSoonDays`, or overdue on a multiple of `RepeatEveryDays`. Queues customer reminders and sends one staff summary. |
| `overdue-invoices` | daily 09:30 | Counts overdue invoices and their outstanding total per shop and notifies payment staff. |
| `low-stock-check` | daily 08:00 | For shops with inventory on, sends a summary of stock lines at or below their minimum. |
| `daily-sales-summary` | daily 21:00 | Reports the day's invoiced total, payments collected and new orders (shop-local day). Skipped when there was no activity. |
| `temp-file-cleanup` | hourly | Deletes report export files older than `ReportExportDays` and marks those exports `expired`. Deletes files under `storage/private/tmp` older than `TempFileHours`. |
| `expired-data-cleanup` | daily 03:00 | `cleanup_expired_data(...)` deletes old processed or dead-lettered outbox messages, read and old notifications, old e-mails, job history, expired auth tokens, and stale worker rows. Business records are never deleted. |

How the schedule works:
- **Due periods:** a daily job is due once the scheduler's local time (`Worker:Schedule:TimeZone`, default `Asia/Kolkata`) passes its `DailyAt`. Its run key is the local date. Interval jobs use the UTC start of their interval as the key.
- **Shop dates:** per-shop jobs compute "today" in the shop's own time zone (shop settings, then the tenant, then the scheduler zone).
- **Once per period, across instances:** `scheduled_job_runs` has a unique (job, run key) row, and the claim is a single `INSERT … ON CONFLICT DO UPDATE … WHERE`. Exactly one worker wins.
  - A failed run is claimed again after `attempts × 5` minutes, up to `Worker:Schedule:MaxAttempts`.
  - A run left `running` by a crashed worker is taken over after `StaleRunMinutes`.
- **Failure isolation:** one shop's failure does not stop the other shops. The run is then marked failed and retried. Shops that already succeeded are not notified twice, because their notification keys include the date.
- **Catch-up:** the scheduler only runs the current period. If the worker was down all day, that day's daily jobs run when it starts (if their time has passed); earlier missed days are not replayed.

## Monitoring

| Where | What |
|---|---|
| `GET /health/background` | `Healthy` when a worker heartbeat is newer than 3 × `HeartbeatSeconds`, otherwise `Degraded`. It is not part of `/health/ready`: the API keeps working without a worker. |
| `GET /api/v1/background/summary` (`background_jobs.view`) | Worker online flag; the shop's outbox counts by status; processed in the last 24 hours with average duration; pending and failed e-mails; the 10 most recent failures. |
| `GET /api/v1/background/events?status&eventType&page&pageSize` (`background_jobs.view`) | The shop's events with status, attempts, last error, timings and duration. |
| `POST /api/v1/background/events/{id}/retry` (`background_jobs.manage`) | Sends a failed or dead-lettered event back to `pending` with fresh attempts. Returns 409 `not_retryable` otherwise. |
| `GET /api/v1/system/background` (`system.monitor`, SaaS admin only) | All workers with liveness, queue totals per status and event type across tenants (counts only, via `outbox_stats()`), the last 50 job runs and the registered jobs. |
| Frontend | The bell in the header (unread count, polled every 60 seconds and after navigation), **Notifications**, **Business → Notification settings** and **Business → Background jobs**. |

**Structured logs** (JSON console) carry the event type, ids, tenant, attempt and duration:

| Event id | Meaning |
|---|---|
| 2100–2102 | dispatcher loop failure; Redis subscription up or failed |
| 2200 | heartbeat failure |
| 2300–2301 | scheduler disabled or failed |
| 3000–3004 | outbox: no handler, retrying failure, dead-lettered, processed (with duration), lease lost |
| 3010 | wake-up signal could not be published |
| 3100–3103 | scheduled job succeeded (items, duration), failed, failed for one shop, temp file not deleted |
| 3200–3201 | e-mail send failed; e-mail logged (Log provider) |

**Permissions:**
- `background_jobs.view`: SaaS admin, shop owner, shop manager.
- `background_jobs.manage`: SaaS admin, shop owner.
- `system.monitor`: SaaS admin.

## Configuration

Every setting can be overridden by environment variable (`Section__Key`). Credentials never belong in files.

| Setting | Default | Environment variable example |
|---|---|---|
| `Redis:Configuration` | `localhost:6379,abortConnect=false,…` | `Redis__Configuration=redis:6379,password=…` |
| `Redis:InstanceName` | `vyapar:` (`vyapar:development:` in Development) | `Redis__InstanceName=vyapar:prod:` (same for API and worker) |
| `Redis:ChannelPrefix` | `vyapar:` | `Redis__ChannelPrefix=vyapar:prod:` |
| `Caching:Enabled` | `true` | `Caching__Enabled=false` |
| `Caching:RedisRetryAfterSeconds` | 30 | `Caching__RedisRetryAfterSeconds=10` |
| `Caching:Minutes:{Catalogue,Pricing,Settings,MasterData,Dashboard}` | 30, 10, 30, 60, 5 | `Caching__Minutes__Pricing=5` |
| `Worker:Outbox:BatchSize` / `Concurrency` | 50 / 2 | `Worker__Outbox__Concurrency=4` |
| `Worker:Outbox:PollIntervalSeconds` | 10 (5 in Development) | |
| `Worker:Outbox:LeaseSeconds` | 300 | |
| `Worker:Outbox:MaxAttempts` | 8 | `Worker__Outbox__MaxAttempts=10` |
| `Worker:Outbox:RetryBaseDelaySeconds` / `RetryMaxDelaySeconds` | 30 / 3600 | |
| `Worker:Schedule:Enabled` / `TimeZone` | `true` / `Asia/Kolkata` | `Worker__Schedule__Enabled=false` |
| `Worker:Schedule:CheckIntervalSeconds` / `StaleRunMinutes` / `MaxAttempts` / `HeartbeatSeconds` | 60 / 60 / 3 / 30 | |
| `Worker:Schedule:Jobs:{job}:DailyAt` / `IntervalMinutes` / `Enabled` | see the jobs table | `Worker__Schedule__Jobs__payment-reminders__DailyAt=10:00` |
| `Worker:Reminders:DueSoonDays` / `RepeatEveryDays` | 3 / 7 | |
| `Worker:Retention:*` | processed outbox 30 days, dead letters 90, read notifications 90, unread 180, e-mails 90, job runs 60, auth tokens 30, report exports 7, temp files 24 hours | `Worker__Retention__ReportExportDays=14` |
| `Email:Provider` | `Log` | `Email__Provider=Smtp` |
| `Email:FromAddress` / `FromName` / `MaxAttempts` | `no-reply@vyapar.local` / `Vyapar` / 5 | |
| `Email:Smtp:Host` / `Port` / `UseSsl` / `UserName` / `Password` | – / 587 / true | `Email__Smtp__Password=…` (secret store only) |

`Email:Provider=Smtp` without `Email:Smtp:Host` fails validation when the options are first used.

## Database objects (migration `20261209043557_AddBackgroundProcessing`)

- **`outbox_messages`:**
  - new columns: `status`, `locked_by`, `locked_until`, `last_attempt_at`, `dead_lettered_at`, `duration_ms`, `idempotency_key`;
  - a status check constraint;
  - indexes `ux_outbox_messages_idempotency`, `ix_outbox_messages_claimable` and `ix_outbox_messages_tenant_status`;
  - existing processed rows are back-filled to `processed`.
- **New tables:**
  - `notifications`, `notification_preferences` and `email_messages`, each with forced RLS;
  - `scheduled_job_runs` and `worker_instances`, which hold no tenant data.
- **Functions (SECURITY DEFINER):** `outbox_claim`, `outbox_complete`, `outbox_fail`, `outbox_stats`, `worker_active_shops`, `cleanup_expired_data`.
- **Other changes:**
  - `report_exports.status` also allows `expired`;
  - permissions `background_jobs.view`, `background_jobs.manage` and `system.monitor` are seeded.

**Deployment notes:**
- The application role needs `SELECT, INSERT, UPDATE, DELETE` on the new tables. Like earlier migrations, this one grants nothing; grants belong to deployment.
- The SECURITY DEFINER functions must be owned by the migration (table-owner) role.
