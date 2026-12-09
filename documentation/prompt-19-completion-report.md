# Prompt 19: PWA, Offline Orders, Push Notifications and Languages (Completion Report)

## Summary

The existing Angular PWA, the transactional outbox, the worker and the notification system (Prompts 01 and 18) were extended. Nothing was duplicated.

- **PWA:**
  - branded manifest with `any` and maskable icons and shortcuts;
  - splash screen;
  - service worker that caches the app shell only and never API data;
  - update banner with a reload the user chooses;
  - install banner;
  - offline fallback page;
  - mobile layout with a bottom navigation bar and an account menu.
- **Offline:**
  - online and offline status in a banner and the sidebar;
  - the catalogue and minimal customer data cached per user, tenant and shop in IndexedDB, and deleted on sign-out;
  - new orders saved as offline drafts and synced idempotently through `clientDraftId` when the connection returns;
  - no confirmation or payment offline;
  - sync only creates orders, so it never overwrites newer server data.
- **Push (FCM):**
  - device registration API;
  - worker `PushDeliveryService` with an FCM HTTP v1 sender;
  - a per-category push preference;
  - invalid tokens removed;
  - retries through the outbox.
  - New events: **payment received** and **shop announcements**. Every existing notification category is now also pushed.
- **In-app notifications:**
  - notification detail page;
  - push column in preferences;
  - push on or off per device;
  - announcement form;
  - incoming pushes shown as toasts.
- **Languages:**
  - English, Hindi and Marathi, from central JSON files, switchable at runtime;
  - saved on the device and on the user profile;
  - navigation, buttons, labels, validation and banners translated;
  - notifications rendered in each recipient's language;
  - master data left as entered.

Details: [pwa-notifications.md](pwa-notifications.md).

## Migration

| Migration | Status |
|---|---|
| `20261209052233_AddPwaNotifications` | Applied to both local databases (ports 55432 and 55433). Down and Up were round-tripped. No model changes are pending. |

What it adds:
- `users.preferred_language`;
- `orders.client_draft_id` with the unique index `ux_orders_client_draft`;
- `notifications.pushed_at` and `push_attempts`, with the pending-push index;
- `notification_preferences.push_enabled`;
- the new categories `payment_received` and `announcement`;
- the `push_subscriptions` table.

## APIs

| Method | Route | Permission |
|---|---|---|
| GET / PUT | `/api/v1/auth/me/preferences` (`{ language }`) | signed in |
| GET | `/api/v1/notifications/{id}` | signed in (own only) |
| GET | `/api/v1/notifications/push-config` | signed in |
| POST / DELETE | `/api/v1/notifications/push-subscriptions` | signed in (own tokens only) |
| POST | `/api/v1/notifications/announcements` (202) | `shop_settings.manage` |

Changed:
- `POST /orders` accepts `clientDraftId`. A retry returns the existing order; the same id used in a different shop or by a different person gets 409 `client_draft_conflict`.
- `PUT /orders/{id}` accepts `expectedUpdatedAt` and returns 409 `order_changed` if the order has changed.
- `GET /auth/me` includes `preferredLanguage`.
- Notification preferences include `pushEnabled`.

**New outbox events** (worker):
- `payments.recorded`, handled by `PaymentReceivedNotificationHandler`;
- `notifications.announcement`, handled by `AnnouncementNotificationHandler`.

## Configuration

New `Push` section. Set it through environment variables or a secret store; `appsettings*.json` was **not** changed.

| Setting | Default |
|---|---|
| `Push__Provider` | `None` (others: `Log`, `Fcm`) |
| `Push__MaxAttempts` | `3` |
| `Push__MaxAgeMinutes` | `240` |
| `Push__Fcm__ProjectId`, `Push__Fcm__ServiceAccountFile` or `Push__Fcm__ServiceAccountJson` | none (worker, secret) |
| `Push__Fcm__Web__ApiKey`, `AuthDomain`, `ProjectId`, `MessagingSenderId`, `AppId`, `VapidKey` | none (API; public values) |

Frontend configuration changes:
- `firebase` dependency (loaded lazily);
- `resolveJsonModule` in `tsconfig.json`;
- `ngsw-config.json` excludes `/api`, `/health` and `/media` from navigation, and has no data groups.

## Files

### Backend

**Domain**
- `Entities/Notifications/Notifications.cs`: new categories, push columns, `PushSubscription`.
- `Entities/Users/User.cs`: `PreferredLanguage` and `UserLanguages`.
- `Entities/Orders/Order.cs`: `ClientDraftId`.
- `Entities/Inventory/Inventory.cs`: new event types.

**Application**
- `Notifications/Notifications.cs`: templates, `IPushSender`, `IPushDeliveryService`.
- `Orders/IOrderRepository.cs`.

**Infrastructure**
- New:
  - `Configuration/PushOptions.cs`;
  - `Notifications/NotificationLocalization.cs`;
  - `Notifications/PushDelivery.cs` (delivery service, Log and FCM senders).
- Updated:
  - `NotificationService.cs` (per-recipient language);
  - `NotificationHandlers.cs` (push, templates, payment and announcement handlers);
  - `Outbox/OutboxEvents.cs`;
  - `Background/ScheduledJobs.cs`;
  - `Reporting/ReportExportProcessor.cs`;
  - `OrderRepository.cs`;
  - EF configurations;
  - `DependencyInjection.cs`;
  - the migration.

**API**
- Orders: DTOs and `OrderService.cs`.
- Notifications: controller, service and DTOs.
- Authentication: controller, service and DTOs (preferences).

**Tests**
- `PwaNotificationTests.cs` (new, 7 tests).
- `ApiTestFixture.cs` (recording push sender).
- `BackgroundProcessingTests.cs`.

### Frontend

New:
- `core/i18n/`: translation service, `t` pipe, preferences service, `translations/en.json`, `hi.json`, `mr.json`, spec.
- `core/pwa/`: connectivity service and interceptor, update service, install service, toast service, spec.
- `core/offline/offline-store.service.ts`.
- `features/orders/offline/`: catalogue service, draft service, drafts page, spec.
- `features/notifications/`: push service, detail page, announcement form, spec. The preferences, list and bell were also updated.
- `features/settings/settings.component.ts`.
- `features/offline/offline-page.component.ts`.
- `shared/layout/pwa-status/`.
- `shared/ui/state.components.ts`.
- `shared/styles/_shell.scss`.
- `application-shell.spec.ts`.
- Icons: maskable 192 and 512, Apple touch icon, badge, favicon 32.

Updated:
- `app.config.ts`, `app.routes.ts`, `app.ts`, `app.spec.ts`, `index.html`, `styles.scss`, `_ui.scss`, `form-validators.ts`;
- `authentication.service.ts` (before-logout hooks, offline permission cache);
- application shell (translated navigation, mobile bottom bar, account menu, sync on reconnect);
- order form (offline draft mode), `orders.routes.ts`, login page (language picker);
- lazy images in the category tree and shop list;
- `manifest.webmanifest`, `ngsw-config.json`, `package.json`, `tsconfig.json`, all icons.

### Documentation

- New: [pwa-notifications.md](pwa-notifications.md), covering PWA setup, offline sync, FCM configuration, notification architecture, languages, performance, build and deploy.
- Updated: `background-processing.md`, `database-schema.md`, `development-setup.md`.

## Test results

| Suite | Result |
|---|---|
| Backend (`dotnet test`) | **215 / 215 passed**, 7 of them new |
| Frontend (`ng test`) | **115 / 115 passed**, 25 of them new in 5 spec files |
| Production build | clean, with no warnings. Initial bundle 353 kB (96 kB over the network); Firebase and the Hindi and Marathi bundles are lazy chunks; the generated `ngsw.json` has no data groups |

**New backend tests**
- Offline draft idempotency and conflicts.
- Language preference and a notification rendered in Hindi.
- Every translation is present.
- Push registration and token reassignment.
- Invalid-token cleanup and the push-off preference.
- Payment-received notification.
- Announcement permission and details.

**New frontend tests**
- Key and placeholder parity across languages.
- Runtime language switching and persistence.
- Translated validation messages.
- Language picker on the sign-in page.
- Update, offline and install banners.
- Connectivity detection.
- ngsw never caches the API.
- Offline store isolation per user.
- Draft sync: once only, offline, refused.
- Catalogue stored without contact details.
- Order form in offline mode.
- Push enable and disable around sign-out.
- Safe push links and server response validation.
- Notification detail, announcement form, Settings.
- Shell navigation by permission and mobile bar.
- Account menu sign-out and connection status.

**Live check in the browser** (Playwright, with the API and worker running and `Push__Provider=Log`):
- the manifest is served (10 icons, 3 shortcuts);
- a manager's announcement is delivered by the worker and opens on its detail page;
- Hindi applies everywhere and survives a reload;
- at 375 px there is no horizontal overflow and the bottom bar shows;
- offline data was downloaded (211 products);
- going offline shows the banner and the order form's offline notice;
- reconnecting shows "Back online";
- the account menu signs out, and browser storage is empty afterwards.

## Pending decisions

1. **FCM credentials:** a Firebase project, web app config, VAPID key and service account are needed. Until they exist, `Push__Provider` stays `None` (or `Log` for development) and the in-app notifications work as before.
2. **Announcement permission:** announcements reuse `shop_settings.manage`. Should there be a dedicated `notifications.announce` permission?
3. **Offline needs the open tab:** the session token stays in `sessionStorage` by design. Offline drafts can be created only in a tab that is already signed in. A closed tab or a restarted PWA needs a sign-in online first. Persisting the session would need a refresh-token design decision.
4. **Translation coverage:** the shell, sign-in, orders offline flow, notifications, settings, validation and PWA banners are translated. Older feature screens (product, pricing, reports and so on) still show English labels and can be translated step by step with the same keys.
5. **Customer e-mails stay in English.** Customers have no language field. Add one?
6. **Product images (`/media`)** are not prefetched, but may be cached by the browser's HTTP cache. Should images be marked `private`/`no-store`?
7. **Database grants:** in deployed environments the application role must be granted access to `push_subscriptions` if grants are not automatic.
8. **Offline customers:** new customers cannot be created offline, which avoids duplicates. Is that acceptable?
9. Earlier open items from Prompts 16–18 are unchanged.
