# Prompt 05 Completion Report – Shop Registration and Business Settings

Full module documentation: [shop-management.md](shop-management.md).

## Delivered

- First-time shop registration that creates the business (tenant), the owner's membership, the Shop Owner role and a default shop with settings, and returns a session scoped to the new business.
- Additional shops per business; listing, viewing, editing, logo upload and removal, activation and deactivation, making a shop the default, and selecting the active shop.
- Per-shop settings for general, billing, tax, order and inventory preferences, stored in `shop_settings`. The business GSTIN is kept on `shops.gst_number`, not stored twice.
- `IFileStorageService` with a local development implementation. Logos are checked by their content (PNG, JPEG or WebP only, 2 MB maximum).
- New permissions `shops.view` and `shops.manage`. Services enforce every permission.
- Angular screens: registration/onboarding, list, profile, edit, settings, and a shop selector in the header, all using reactive forms with the same validation rules as the API.

## Fixes to Earlier Prompts

1. **Every `[Authorize]` endpoint returned 401.** `Program.cs` called `UseAuthentication()` but not `UseAuthorization()`. ASP.NET Core then inserted authorization at the start of the pipeline, before the bearer token was read. `app.UseAuthorization()` is now explicit. A duplicate `UseCors` call was removed.
2. **Shop selection had no effect.** `TenantResolutionMiddleware` ignored the `shop_id` claim and always used the default shop. It now uses the claim when that shop is active in the tenant. It also sets the PostgreSQL tenant setting before reading shops, so the lookup works under row-level security.
3. **Permission failures returned 401**, which the frontend treats as an expired session. Typed exceptions now map to 400 (with field errors), 403, 404 and 409.
4. The frontend never loaded permissions, so permission-based UI hid everything. The shell now loads them. `login.component.ts` had a non-UTF-8 byte, now fixed.

## Migration

`20261205074334_AddShopProfileAndBusinessSettings` adds only columns, constraints and one index; it creates no tables. It backfills existing `shop_settings` rows and seeds the two new permissions with their role mappings. Details are in [shop-management.md](shop-management.md#database-changes).

## Tests

- Backend: 26 passed, 0 failed. This includes 6 new HTTP integration scenarios that run under a non-superuser role with RLS enforced, and new unit tests for the GSTIN, PAN, mobile, PIN and logo validators. The 13 existing tests still pass.
- Frontend: 9 passed, 0 failed. Production build has no budget warnings.
- Manual smoke test against the running API: register, log in, register a first shop, upload a logo (an executable renamed to `.png` was rejected), update settings, add a shop, switch shops, check CORS from `localhost:4200`.

## Pending

- No per-shop staff assignment: a member's permissions apply to every shop in the business.
- No member-invitation screen. Non-owner members are added in the database for now.
- S3 storage provider, and removing orphaned logo files if a request fails after a logo is replaced.
- Changes to the next invoice number are not checked against issued invoices. The billing module must stop it from going below the last issued number.
- Production runtime database role (carried over from Prompt 03). One related gap remains from Prompt 04: when RLS is enforced, `AuthenticationService.GetTenantsAsync` cannot read the names of the user's other businesses. Only users who belong to more than one business are affected.
