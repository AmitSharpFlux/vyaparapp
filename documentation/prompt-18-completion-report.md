# Prompt 18: Redis Caching, Background Worker and Notifications (Completion Report)

## Summary

The existing Redis service, transactional outbox and worker from Prompts 01, 16 and 17 were extended, not duplicated. There is no second cache, queue or worker.
- **Caching:**
  - Tenant-scoped Redis caching with region version tokens covers the catalogue (category tree, product, SKU), master data (units, customer types), settings (shop settings, GST rates, payment methods) and pricing (price lists, price and customer-price resolution). The dashboard TTL is now configurable.
  - Caches are invalidated after commit, from SaveChanges, so no service code had to remember to do it.
  - A circuit breaker falls back to PostgreSQL while Redis is down.
- **Outbox:**
  - Order status, bulk fulfillment and return approval events are written in the same transaction as the change, each with an idempotency key.
  - Claims use leases (restart recovery). Failures retry with exponential back-off, then go to a dead-letter state with full history. Status, attempts, timings and durations are recorded.
  - Redis pub/sub wakes the worker immediately; polling remains the fallback.
- **Notifications:**
  - In-app notifications and e-mail for 8 categories: order status, bulk fulfillment, return decisions, payment reminders, overdue invoices, low stock, daily sales summary and report ready.
  - Per-shop preferences.
  - Idempotent: re-processing never duplicates a notification or an e-mail.
- **Scheduled jobs:** payment reminders, overdue invoices, low-stock check, daily sales summary, temp and report file cleanup, and expired data cleanup. Each runs once per period across any number of worker instances.
- **Monitoring:**
  - worker heartbeats and `/health/background`;
  - per-shop background summary and event list with manual retry;
  - a platform-wide system monitor;
  - structured log events with duration and attempt counts.
- **UI:** a notification bell with unread count, a Notifications page, Notification settings and a Background jobs page.

Details: [background-processing.md](background-processing.md).

## Migrations

| Migration | Status |
|---|---|
| `20261209043557_AddBackgroundProcessing` | Applied to both local databases (ports 55432 and 55433). Down and Up were round-tripped on both. `has-pending-model-changes` reports none. |

What it does:
- extends `outbox_messages` with status, lease, attempt, dead-letter, duration and idempotency columns, plus indexes, and back-fills existing processed rows;
- creates `notifications`, `notification_preferences` and `email_messages` (each with forced RLS), and `scheduled_job_runs` and `worker_instances`;
- replaces `outbox_claim`, `outbox_complete` and `outbox_fail`, and adds `outbox_stats`, `worker_active_shops` and `cleanup_expired_data`;
- allows the `expired` report export status;
- seeds `background_jobs.view`, `background_jobs.manage` and `system.monitor`.

## Worker jobs

**Outbox handlers** (event-driven):

| Event | Handler | Effect |
|---|---|---|
| `orders.status_changed` | `OrderStatusNotificationHandler` | notifies the creator; "needs confirmation" goes to `orders.confirm` holders |
| `orders.fulfillment_updated` | `FulfillmentNotificationHandler` | notifies `bulk_orders.manage` holders and the creator |
| `returns.status_changed` | `ReturnDecisionNotificationHandler` | notifies approvers while pending, then the person who raised the return |
| `inventory.low_stock` | `LowStockOutboxHandler` | notifies `inventory.manage` holders (previously it only logged) |
| `reports.export_requested` | `ReportExportOutboxHandler` | builds the export (Prompt 17), then sends `report_ready` |

**Scheduled jobs:**

| Job | Default schedule |
|---|---|
| `payment-reminders` | daily 09:00 IST |
| `overdue-invoices` | daily 09:30 |
| `low-stock-check` | daily 08:00 |
| `daily-sales-summary` | daily 21:00 |
| `temp-file-cleanup` | hourly |
| `expired-data-cleanup` | daily 03:00 |

**Hosted services:** `OutboxDispatcherService` (concurrent loops plus the Redis wake-up), `ScheduledJobService`, `WorkerHeartbeatService` and `WorkerHealthMonitorService`.

## APIs

| Method | Route | Permission |
|---|---|---|
| GET | `/api/v1/notifications` | signed in |
| GET | `/api/v1/notifications/unread-count` | signed in |
| POST | `/api/v1/notifications/{id}/read` | signed in (own notifications only) |
| POST | `/api/v1/notifications/read-all` | signed in |
| GET / PUT | `/api/v1/notifications/preferences` | `shop_settings.manage` |
| GET | `/api/v1/background/summary` | `background_jobs.view` |
| GET | `/api/v1/background/events` | `background_jobs.view` |
| POST | `/api/v1/background/events/{id}/retry` | `background_jobs.manage` |
| GET | `/api/v1/system/background` | `system.monitor` |
| GET | `/health/background` | anonymous, like the other health checks |

## Files

**Backend: created**
- Domain: `Entities/Notifications/Notifications.cs`, `Entities/Background/Background.cs`
- Application: `Caching/ITenantCache.cs`, `Notifications/Notifications.cs`
- Infrastructure:
  - `Caching/TenantCache.cs` (regions, versions, cache, invalidation interceptor)
  - `Configuration/CachingOptions.cs`, `Configuration/WorkerOptions.cs` (outbox, worker identity, e-mail, schedule, retention and reminder options)
  - `Outbox/OutboxEvents.cs` (event interceptor, Redis connection, wake-up signal)
  - `Notifications/NotificationService.cs` (publishing, e-mail delivery, Log and SMTP senders)
  - `Notifications/NotificationHandlers.cs` (`TenantWorkRunner` and the four notification handlers)
  - `Background/BackgroundStore.cs`, `Background/ScheduledJobs.cs`
  - `HealthChecks/WorkerHeartbeatHealthCheck.cs`
  - `Persistence/Configurations/Notifications/NotificationConfigurations.cs`
  - migration `20261209043557_AddBackgroundProcessing` (with its designer file)
- API: `Modules/Notifications/` (DTOs, service, controller), `Modules/Background/` (DTOs, monitor service, controllers)
- Worker: `BackgroundJobs/Scheduling/ScheduledJobService.cs`, `BackgroundJobs/SystemHealth/WorkerHeartbeatService.cs`
- Tests: `BackgroundProcessingTests.cs` (13 tests)

**Backend: updated**
- Caching and DI: `Caching/RedisCacheService.cs` (circuit breaker), `Reporting/ReportCaching.cs` (old interceptor removed), `DependencyInjection.cs`
- Outbox: `Outbox/OutboxDispatcher.cs` (leases, durations, dead letters), the outbox store in `InventoryRepository.cs`, `IInventoryRepository.cs` (retry policy, signal)
- Domain and persistence: `Inventory.cs` (outbox columns, statuses, event types), `InventoryConfigurations.cs`, `ReportConfigurations.cs`, `Reporting.cs` (`expired`), `ReportExportProcessor.cs` (`report_ready`), `VyaparDbContext.cs`, `AuthorizationConfigurations.cs`, `RedisOptions.cs` (`ChannelPrefix`), the model snapshot
- API services now cached: `ProductCategoryService`, `ProductService`, `ProductSkuService`, `UnitService`, `ShopSettingsService`, `GstCalculationService`, `CustomerService`, `PaymentMethodService`, `PriceListService`, `PricingEngineService`
- API wiring: `ReportService` (configurable dashboard TTL and cache switch), `PermissionCodes.cs`, `Program.cs` (services, `/health/background`)
- Worker: `Program.cs`, `OutboxDispatcherService.cs`, `appsettings.json`, `appsettings.Development.json` (instance name now matches the API)
- Tests: `InventoryApiTests.cs` and `ReportsApiTests.cs` (new constructors; the low-stock assertion now filters by event type, because orders now raise events too)

**Frontend: created**
- `features/notifications/`: `notifications.service.ts`, `notification-bell.component.ts`, `notification-list.component.ts`, `notification-preferences.component.ts`, `background-monitor.component.ts`, `notifications.routes.ts`, `notifications.spec.ts` (5 tests)

**Frontend: updated**
- `app.routes.ts` (`/notifications`, `/background`)
- the application shell: the bell in the header, plus **Notification settings** and **Background jobs** links

**Docs**
- created: `background-processing.md`, this report
- updated: `database-schema.md`, `development-setup.md` (worker notes and environment variables), `inventory.md`, `reports.md`

`backend/src/Vyapar.Api/appsettings*.json` were not changed.

## Test results

- **Backend:** 208 of 208 passed, including 13 new tests:
  - caching and invalidation, tenant isolation of cache keys, version bumps, Redis-down fallback;
  - outbox written with the change, idempotency keys, processing into notifications, duplicate handling;
  - retry with back-off, dead letter, manual retry and cross-tenant refusal;
  - concurrent claims never overlap, recovery of expired leases, late completion refused;
  - once-per-period job claims across two runners, failed-run back-off and retry, stale-run takeover, due-period calculation;
  - payment reminder and overdue jobs (customer e-mail sent once, no duplicates on rerun);
  - retention cleanup;
  - worker health check, monitor permissions, preferences.
- **Frontend:** 90 of 90 passed (5 new); the production build is clean.
- **Live check (Playwright, local stack, worker running):**
  - sales staff submitted an order;
  - the manager's notification arrived about 2 seconds later, through the Redis wake-up rather than the poll;
  - clicking it opened the order;
  - the Background jobs page showed the worker online with processed events and durations;
  - Notification settings listed the 8 categories.
- **On worker start** the due daily jobs ran once and were recorded in `scheduled_job_runs`.

## Pending decisions

1. **Bulk import and export stay synchronous.** Today's CSV and Excel imports are small and validated in the request. Moving them onto the outbox and job infrastructure is straightforward if large files appear.
2. **Invoice PDFs stay on demand** (generated and stored on first download, Prompt 14). Pre-generating them in the worker would add load without a clear benefit.
3. **Authentication e-mails** (verification, password reset) still use the Prompt 02 development e-mail service rather than the new `IEmailSender`. Should they move to SMTP together?
4. **Customer payment-reminder e-mails** are off until a shop enables e-mail for "Payment reminders". Is the wording acceptable, and should SMS or WhatsApp follow?
5. **Deployment grants:** the application role needs `SELECT, INSERT, UPDATE, DELETE` on the five new tables. As before, migrations do not grant.
6. **Missed days are not replayed.** If the worker is down for a whole day, that day's reminders and summaries are skipped. Should reminders catch up?
7. **Still open from earlier:**
   - whether sales staff should keep `orders.confirm`;
   - GST is off for Sumitfood;
   - committing and pushing to `main`, and deleting the remote `master` branch.
