# PWA, Offline Orders, Push Notifications and Languages

This document covers the Prompt 19 work:
- the installable app and its service worker;
- offline drafts and sync;
- Firebase Cloud Messaging (FCM) push;
- in-app notifications;
- English, Hindi and Marathi.

It builds on the outbox, worker and notification system described in [background-processing.md](background-processing.md).

## 1. PWA setup

| Piece | Where |
|---|---|
| Web manifest | `frontend/public/manifest.webmanifest` |
| Icons | `frontend/public/icons/` |
| Service worker config | `frontend/ngsw-config.json` |
| Registration | `provideServiceWorker('ngsw-worker.js', { enabled: !isDevMode(), registrationStrategy: 'registerWhenStable:30000' })` in `app.config.ts` |
| Splash screen | inline markup inside `<app-root>` in `src/index.html` |
| Offline page | `/offline` (`features/offline/offline-page.component.ts`) |

**Manifest**
- Name "Vyapar Business Workspace", short name "Vyapar".
- `start_url` is `/?source=pwa` and scope is `/`.
- Theme colour is green `#123c2c`.
- Icons have separate `any` and `maskable` sets at 72–512 px. There is also an Apple touch icon, a 72 px badge and favicons.
- Shortcuts: New order, Orders, Notifications.

**Splash screen**
- The inline markup in `index.html` shows until Angular boots, then Angular replaces the contents of `<app-root>`.
- Apple meta tags make the installed app run full screen with a status bar that matches the theme.

**What the service worker caches**
- `app` group (prefetch): `index.html`, the JS and CSS bundles, the manifest, the favicon and the icons.
- `assets` group (lazy): other static files.
- `dataGroups` is empty, so API responses are never stored. A spec test enforces this.
- `navigationUrls` exclude `/api/**`, `/health/**` and `/media/**`, so the worker never answers those paths with `index.html`.

**Updates**
- `PwaUpdateService` checks for a new version once the app is stable and then every 6 hours.
- When a new version is ready, a banner offers **Reload**. The app never reloads on its own, so a half-filled form is never lost.
- If the service worker reports an unrecoverable state, the app asks the user to reload.

**Install**
- `InstallService` keeps the browser's `beforeinstallprompt` event and shows an **Install** banner, also available under Settings.
- A dismissal is remembered in `localStorage` (`vyapar_install_dismissed`).

**Offline page**
- Shown when a lazy route chunk cannot be downloaded (`withNavigationErrorHandler`).
- Lists what still works offline (including offline drafts) and offers a retry and a link home.

## 2. Offline mode and sync

### Connectivity

`ConnectivityService` combines two signals:
- the browser's `online` and `offline` events;
- the result of real requests: `connectivityInterceptor` treats status 0 as unreachable and any response as reachable.

On a phone that is "connected" but cannot reach the server, the app therefore still switches to offline mode.

The app shows connectivity in two places:
- a banner at the top;
- the sidebar footer, which reads Online or Offline and shows the number of pending drafts.

After reconnecting it shows "Back online" and starts a sync.

### What is stored on the device

Data is kept in IndexedDB by `OfflineStoreService`. When IndexedDB is unavailable it falls back to memory.

| Key | Contents | Notes |
|---|---|---|
| `catalogue:skus` | sellable SKUs with product name, code, barcode and minimum quantity | up to 2,000 (20 pages × 100) |
| `catalogue:customers` | id, code, name, city, type, active flag | **no** mobile, WhatsApp, e-mail, GSTIN or company name |
| `catalogue:info` | time of the last download, counts | the catalogue refreshes at start-up when online and more than 6 h old |
| `drafts` | offline draft orders | see below |

Rules for stored data:
- Every key is scoped `user:tenant:shop`. Another user, tenant or shop on the same device sees nothing.
- Signing out deletes the signed-in user's data (`registerBeforeLogout` → `clearUser`). Pending drafts are synced first if possible.
- Only users with `orders.create`, `products.view` and `customers.view` can download offline data.
- Prices are **not** stored. The server prices every order when it is synced.
- Authentication tokens remain in `sessionStorage`, as before, never in `localStorage` or IndexedDB.
- The permission list is cached in `sessionStorage` (`vyapar_permissions`) so guards keep working offline. It is cleared on sign-out.

### Offline drafts

When a new order is opened offline, the order form switches to draft mode:
- customer and SKU search use the saved catalogue;
- the button reads **Save draft offline**.

If the connection drops while a new order is being saved, the order is saved as an offline draft instead of being lost.

What cannot happen offline:
- No order is **confirmed** and no **payment** is recorded. Neither button exists in offline mode, and the draft always becomes a server *draft*.
- No new customer can be created offline. That would need a server-side duplicate check.

Drafts are listed at `/orders/offline-drafts`, which needs `orders.create`. Each draft has a status:
- `pending`: waiting to be sent;
- `synced`: the server accepted it, and the order number is shown;
- `failed`: the server refused it, and its reason is shown. A failed draft can be discarded.

### Sync and conflict handling

`OfflineDraftService.sync()` runs:
- on reconnect;
- at start-up;
- before sign-out;
- on demand.

Two sync calls at the same time share one run.

**Idempotent create**
- Each draft carries a `clientDraftId` (a UUID) that is sent with `POST /orders`.
- A unique index on `(tenant_id, client_draft_id)` means a retried request returns the order it already created and never creates a second one.
- If the same id was already used in a different shop or by a different person, the server returns **409** `client_draft_conflict`.

**Create only, never update**
- Sync never updates an existing server order, so stale offline data cannot overwrite newer server data.
- Editing a draft that is already on the server is a separate, online-only operation. `PUT /orders/{id}` accepts an optional `expectedUpdatedAt`. If the order changed in the meantime, the server returns **409** `order_changed` and the user reloads.

**Errors**
| Response | What sync does |
|---|---|
| Network error (status 0) | keeps the draft pending and stops the run |
| 4xx, for example an SKU that is no longer sellable | marks the draft `failed` with the server's message; it is not retried |
| 5xx (server unavailable) | treated like a network error: keeps the draft pending and stops the run |

## 3. Push notifications (FCM)

### Architecture

```
domain change ─▶ outbox event (same transaction)
     ─▶ worker handler ─▶ NotificationService (in-app rows, per-recipient language)
     ─▶ PushDeliveryService ─▶ IPushSender (FCM HTTP v1)
     ─▶ EmailService (unchanged)
```

**Delivery steps**
1. Handlers call `NotificationService` as before. Push then runs in the same outbox delivery step, before e-mail.
2. `PushDeliveryService` selects the notifications created for that event's source keys that are not yet pushed (`pushed_at IS NULL`). It skips any that have had `Push:MaxAttempts` attempts or are older than `Push:MaxAgeMinutes`.
3. For each notification it sends to every registered device of the recipient. If a device's token is reported invalid (`UNREGISTERED`, 404 or 410), the token is deleted.
4. The notification is marked pushed once every device has been tried. If a temporary failure happens, the attempt count goes up and the error is rethrown, so the outbox retries with back-off. E-mail still goes out first.

**Preferences and per-device language**
- Push follows the per-shop, per-category **Push** preference (`notification_preferences.push_enabled`, default on), alongside the in-app and e-mail settings.
- Each push uses the recipient's language. The text was already rendered in that language when the notification row was created.

**Message payload**
- The `webpush.notification` payload carries the title, body, icon and badge.
- `data.onActionClick.default = { operation: 'navigateLastFocusedOrOpen', url }`, so the Angular service worker displays it and opens the right screen when it is tapped.
- Links are always app-relative paths.
- While the app is open, an incoming push shows an in-app toast and refreshes the unread count.

### Events that produce push

| Category | Trigger |
|---|---|
| `order_status` | new order needing confirmation, confirmation, every status change |
| `bulk_fulfillment` | bulk fulfillment progress |
| `payment_received` (new) | a payment is recorded (`payments.recorded` outbox event, captured automatically on insert). Goes to `payments.view` holders, except the person who recorded it |
| `payment_reminder`, `overdue_invoices` | scheduled jobs |
| `return_decision` | return pending, approved or rejected |
| `low_stock` | low-stock events and the daily check |
| `announcement` (new) | `POST /notifications/announcements` (needs `shop_settings.manage`). Goes to everyone in the shop with `shops.view` |
| `daily_sales_summary`, `report_ready` | scheduled job or report export |

### Device registration

| API | Purpose |
|---|---|
| `GET /api/v1/notifications/push-config` | whether push is enabled, plus the **public** Firebase web config and VAPID key |
| `POST /api/v1/notifications/push-subscriptions` | `{ token }`: register this device for the signed-in user and the active tenant |
| `DELETE /api/v1/notifications/push-subscriptions` | `{ token }`: remove this device; only the caller's own tokens can be removed |

Security of registration:
- All three endpoints need authentication.
- Token format is validated: 20–500 characters, `[A-Za-z0-9_:-]`.
- Each user keeps at most 10 devices; the ones seen least recently are dropped.
- A token always belongs to the person who registered it last. If someone else signs in on a shared device, the token moves to them, so the previous user stops receiving that device's pushes.
- Sign-out deletes the token on the server and in Firebase before the session is cleared.

The Firebase JS SDK (`firebase/messaging`) is loaded **lazily**, only when someone turns push on. It uses the Angular service worker's registration, so no separate `firebase-messaging-sw.js` is needed.

### FCM configuration

Set these through environment variables, user secrets or a secret store. **Never** put them in `appsettings*.json`.

| Setting | Used by | Example / notes |
|---|---|---|
| `Push__Provider` | API + worker | `None` (default; nothing is sent), `Log` (writes pushes to the log; for development), `Fcm` |
| `Push__MaxAttempts` | worker | default `3` |
| `Push__MaxAgeMinutes` | worker | default `240`; older notifications are not pushed |
| `Push__Fcm__ProjectId` | worker | Firebase project id |
| `Push__Fcm__ServiceAccountFile` *or* `Push__Fcm__ServiceAccountJson` | worker | service account with the *Firebase Cloud Messaging API Admin* role. **Secret.** |
| `Push__Fcm__Web__ApiKey`, `__AuthDomain`, `__ProjectId`, `__MessagingSenderId`, `__AppId` | API | the Firebase **web app** config; public values |
| `Push__Fcm__Web__VapidKey` | API | public key of the Web Push certificate (Firebase console → Cloud Messaging) |

Steps in the Firebase console:
1. Create a project and add a Web app. Copy its config into `Push__Fcm__Web__*`.
2. Under Cloud Messaging → Web configuration, generate a key pair and copy the public key into `Push__Fcm__Web__VapidKey`.
3. Create a service account key (Project settings → Service accounts). Store the JSON in a secret store and point `Push__Fcm__ServiceAccountFile` at it, or pass its contents in `Push__Fcm__ServiceAccountJson`.
4. Set `Push__Provider=Fcm` on both the API and the worker.

The worker signs an RS256 JWT with the service account key, exchanges it for an OAuth token (cached until shortly before it expires) and calls `https://fcm.googleapis.com/v1/projects/{id}/messages:send`.

Browser requirements:
- Push needs HTTPS. `localhost` is accepted.
- Push needs a production build, because the service worker is off under `ng serve`.
- On iOS (16.4 and later), push works only when the app has been installed to the home screen.

## 4. In-app notifications

| Feature | Where |
|---|---|
| Bell with unread count | top bar; polls every 60 s while online, and refreshes when a push arrives |
| List with filters (unread, category) and paging | `/notifications` |
| Details | `/notifications/:id`; opening it marks the notification read |
| Mark read and mark all read | list and bell |
| Preferences (in-app, e-mail and push per category) | `/notifications/preferences` (`shop_settings.manage`) |
| Push on or off for this device | `/settings` |
| Send announcement | `/notifications/announce` (`shop_settings.manage`) |

Server responses are checked by `sanitizeNotification`:
- an item without an id or title is dropped;
- a link that is not an app path (`/…`, not `//…`) is removed.

## 5. Languages

**Bundles**
- UI translations are in `frontend/src/app/core/i18n/translations/{en,hi,mr}.json`.
- English is bundled with the app. Hindi and Marathi are separate lazy chunks.
- A spec test checks that all three files have the same keys and placeholders.

**Using translations in code**
- In templates: `{{ 'nav.orders' | t }}`, or `{{ 'shell.pendingDrafts' | t: { count: n } }}`.
- In code: `translate('key', params)`, or `TranslationService.t`.
- A missing key falls back to English, then to the key itself.

**Choosing a language**
- The choice is saved in `localStorage` (`vyapar_language`), so the sign-in page already uses it.
- When signed in, it is also saved on the user's profile:
  - `GET` and `PUT /api/v1/auth/me/preferences` with `{ language }`;
  - `users.preferred_language`, which is `en`, `hi` or `mr` (check constraint).
- The profile value is applied after sign-in, so the language follows the person across devices.
- The language can be chosen on the sign-in page or under Settings.

**Server-side text**
- Notifications are rendered in each **recipient's** language by `NotificationLocalizer`.
- Handlers pass a template key and arguments. Arguments starting with `@` are status codes and are translated through a label table.
- If a translation is missing, the English text from the handler is used. A unit test lists any missing translations.
- E-mails to external customers stay in English.

**Master data** is never translated. Product, customer and category names, units and shop names are shown exactly as entered.

**Adding a language**
1. Add `xx.json` with every key; the key-parity test will tell you about any gaps.
2. Add the language to `LANGUAGES` in `translation.service.ts`, with a lazy `import()`.
3. Add the code to `UserLanguages.All` in `User.cs`, and add a migration that widens `ck_users_preferred_language`.
4. Add templates and status labels for it in `NotificationLocalization.cs`.

## 6. Performance

- All feature areas are lazy routes. The initial bundle is about 353 kB (about 96 kB over the network).
- Firebase, Hindi and Marathi load only when they are needed.
- Lists are paginated on the server. The offline catalogue downloads in pages of 100.
- Images in lists (products, categories, shops) use `loading="lazy"`.
- Components clean up subscriptions with `takeUntilDestroyed` and signals.
- Server-side caching is unchanged (Redis, Prompt 18).

## 7. Build and deploy

```powershell
cd frontend
npm ci
npm run build            # dist/vyapar-web/browser with ngsw-worker.js, ngsw.json, manifest
npm test -- --watch=false
```

When deploying:
- Serve `dist/vyapar-web/browser` over **HTTPS**, with a fallback to `index.html` for app routes.
- Proxy `/api`, `/health` and `/media` to the API.
- Send `Cache-Control: no-cache` for `index.html`, `ngsw.json` and `ngsw-worker.js`. The hashed bundles can be cached for a long time.
- Set the `Push__*` variables on the API and the worker. Leave `Push__Provider` at `None` to turn push off.
- Run the migration `20261209052233_AddPwaNotifications`.
- If the database's application role does not get automatic grants on new tables, grant it access to `push_subscriptions`.
- To test the PWA locally, serve the production build (for example `npx http-server dist/vyapar-web/browser -p 8080 --proxy http://localhost:8080?`) or use any static server with an SPA fallback.
