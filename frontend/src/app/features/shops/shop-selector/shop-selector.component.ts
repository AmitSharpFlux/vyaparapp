import { Component, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { catchError, of, switchMap } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { ShopPermissions } from '../shop.models';
import { ShopService } from '../shop.service';

/** Header control that shows the active shop and switches between active shops of the business. */
@Component({
  selector: 'app-shop-selector',
  template: `
    @if (canView() && shops().length > 0) {
      <label class="selector">
        <span>Shop</span>
        <select [value]="activeShopId()" [disabled]="switching() || shops().length < 2" (change)="select($any($event.target).value)" aria-label="Active shop">
          @for (shop of shops(); track shop.shopId) {
            <option [value]="shop.shopId" [selected]="shop.shopId === activeShopId()">{{ shop.shopName }}</option>
          }
        </select>
      </label>
    }
  `,
  styles: `
    .selector { display: grid; gap: 2px; }
    span { color: #7a867d; font-size: 0.68rem; font-weight: 700; letter-spacing: 0.08em; text-transform: uppercase; }
    select { max-width: 220px; padding: 7px 10px; border: 1px solid #d9e4da; border-radius: 10px; color: #1d3025; background: #fff; font-weight: 600; }
    @media (max-width: 520px) { select { max-width: 150px; } }
  `,
})
export class ShopSelectorComponent {
  private readonly auth = inject(AuthenticationService);
  private readonly shopService = inject(ShopService);
  private readonly router = inject(Router);

  protected readonly canView = computed(() => this.auth.hasPermission(ShopPermissions.view));
  protected readonly switching = signal(false);
  protected readonly shops = toSignal(
    toObservable(this.auth.activeShopId).pipe(switchMap(() => this.shopService.list().pipe(catchError(() => of([]))))),
    { initialValue: [] },
  );
  protected readonly activeShopId = computed(() => this.shops().find((shop) => shop.isCurrent)?.shopId ?? this.auth.activeShopId());

  protected select(shopId: string): void {
    if (!shopId || shopId === this.activeShopId()) return;
    this.switching.set(true);
    this.shopService.select(shopId).subscribe({
      next: () => {
        this.switching.set(false);
        // Re-enter the current route so the page reloads its data for the newly active shop.
        const url = this.router.url;
        this.router.navigateByUrl('/', { skipLocationChange: true }).then(() => this.router.navigateByUrl(url));
      },
      error: () => this.switching.set(false),
    });
  }
}
