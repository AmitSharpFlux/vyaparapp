# Security Audit (Prompt 20)

Scope: the API, the worker, the database, the frontend, the file storage and the deployment configuration.
Each finding is marked **Fixed**, **OK** (reviewed, already sound) or **Open** (needs a decision or action).

## Findings

| # | Area | Finding | Status |
|---|---|---|---|
| 1 | Rate limiting | The sign-in limit (5 per minute) was **global**: five failed sign-ins anywhere blocked every user, while one attacker was barely limited. | **Fixed:** per-IP limits for sign-in (10/min) and account endpoints (30/min: register, refresh, verify, password reset and change); a per-user API limit (1200/min); 429 responses with `Retry-After`. Configurable through `Security:*`. |
| 2 | Refresh tokens | A stolen refresh token that had already been rotated was simply refused, so theft went unnoticed. | **Fixed:** reuse after a 30-second grace period (kept for two tabs refreshing at once) revokes **every** session of that person. |
| 3 | Refresh tokens | Refresh did not check that the person was still active, or still a member of the business the token was for. | **Fixed:** inactive people get no new token and their sessions are revoked; a lost membership is dropped from the new token. |
| 4 | Passwords | Changing the password left every other session signed in. | **Fixed:** all other sessions are revoked; the current one stays. A password reset already revoked all sessions. |
| 5 | Account enumeration | A sign-in for an unknown e-mail returned faster than a wrong password. | **Fixed:** the same hashing work in both cases and identical responses. Forgot-password already answers 202 either way. |
| 6 | Sensitive data | Verification and reset tokens were only **written to the debug log**. In production no e-mail was ever sent, and tokens would leak with debug logging on. | **Fixed:** account e-mails go through the configured e-mail provider (SMTP in production) with links to the app (`App:PublicUrl`); the log provider records only recipient and subject. New `/auth/verify-email` page. |
| 7 | Tenant isolation | Locally, and potentially in production, the API connects as the PostgreSQL **superuser, which bypasses RLS**. Isolation then relied only on application filters. | **Fixed:** `database/roles/create-app-role.sql` creates a non-superuser, non-BYPASSRLS runtime role with default privileges. The API and worker **refuse to start** outside Development with a role that bypasses RLS. Tests run as such a role. |
| 8 | Tenant isolation | Checked whether any tenant table lacks forced RLS. | **OK:** 73 tables have forced RLS. A test pins the three deliberate exceptions: `refresh_tokens` and `push_subscriptions` (person-level, accessed by user or token hash), and `outbox_messages` (worker through SECURITY DEFINER functions). An end-to-end test confirms that a second business cannot read A's customers, orders, invoices, payments, products or stock, by id, in lists, or through writes that reference them, and that PostgreSQL returns 0 of A's rows in B's context. |
| 9 | Headers | The API sent no security headers. | **Fixed:** `nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`, `Permissions-Policy`, COOP; on `/api`, `CSP default-src 'none'` and `Cache-Control: no-store`; HSTS outside Development. The web image sends a strict CSP (`script-src 'self'`; the critical-CSS inline script was removed). Caddy adds HSTS. |
| 10 | Reverse proxy | Behind a proxy, client IPs (rate limits, logs) and the scheme were wrong. | **Fixed:** forwarded headers are trusted only from configured proxy networks. |
| 11 | Configuration | Production could start with the development JWT key, sample passwords, open CORS or `AllowedHosts=*`. | **Fixed:** the start-up check refuses all of these (tested). |
| 12 | Frontend sessions | When the access token expired, parallel requests each started a refresh; with rotation the extras failed and **signed the person out**. | **Fixed:** one shared refresh in flight (tested). |
| 13 | SQL injection | Reviewed all raw SQL. | **OK:** parameterised (`FromSqlInterpolated`, `ExecuteSqlInterpolated`, command parameters); dynamic identifiers come only from constants. |
| 14 | XSS | Angular escapes bindings; no `innerHTML` with server data. Notification links are restricted to app-relative paths. Uploads are content-sniffed (PNG, JPEG or WebP only; SVG refused). `/media` serves image types only with `nosniff` and `CSP default-src 'none'`. | **OK** |
| 15 | CSRF | The API authenticates with a bearer header, which browsers do not send automatically. The refresh cookie is `HttpOnly; Secure; SameSite=Strict; Path=/api/v1/auth`. CORS allows only the configured origins (tested). | **OK** |
| 16 | Password hashing | ASP.NET Core Identity `PasswordHasher` (PBKDF2-HMAC-SHA512, 100k iterations, salted). Tokens are 64 random bytes, stored only as SHA-256 hashes. | **OK** |
| 17 | Authorization | Permission codes are checked on every endpoint (no role names in code); a membership is re-checked on every request. | **OK:** existing tests plus the workflow tests (cashier cannot confirm an order; sales staff cannot approve a return). |
| 18 | Files | S3 objects are private, and `private/` keys are never served publicly (tested against MinIO). Invoice and credit-note PDFs are only served through authorized endpoints. Storage keys are validated against path traversal. | **OK** (S3 **added**) |
| 19 | Errors | Errors are ProblemDetails with a trace id; no exception details or stack traces (tested). Swagger only in Development. | **OK** |
| 20 | Secrets | No production secret is in the repository or the images. `appsettings*.json` contain local-only development values, which gitleaks allow-lists by exact value. Deploy env files are git-ignored and come from the CI secret store. | **OK** |
| 21 | Account lockout | Per-IP limits slow guessing, but a distributed attack on one account is not locked out per account. | **Open:** decide on per-account lockout or CAPTCHA after N failures. |
| 22 | E-mail verification | Sign-in does not require a verified e-mail. | **Open:** product decision. |
| 23 | Access token in `sessionStorage` | Readable by any script on the page if XSS ever happened; mitigated by the strict CSP. | **Open (accepted):** moving to an in-memory token would make offline drafts after a reload impossible. |
| 24 | Dependency and image scanning | Added to CI (NuGet, npm audit, gitleaks, Trivy). | **Open:** they have **not run yet**. They run on the first push to GitHub. |
