import { Component, computed, inject, signal, viewChild } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { catchError, concatMap, map, Observable, of } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { ShopFormComponent, ShopFormSubmit } from '../shop-form/shop-form.component';
import { Shop } from '../shop.models';
import { ShopService } from '../shop.service';
import { applyServerErrors } from '../shop-validators';

/**
 * Shop registration. Without a selected business this is first-time onboarding (creates the business and its
 * default shop); inside a business it adds another shop. The logo, if chosen, is uploaded after the shop exists.
 */
@Component({
  selector: 'app-shop-registration',
  imports: [ShopFormComponent, RouterLink],
  templateUrl: './shop-registration.component.html',
  styleUrl: './shop-registration.component.scss',
})
export class ShopRegistrationComponent {
  private readonly shops = inject(ShopService);
  private readonly auth = inject(AuthenticationService);
  private readonly router = inject(Router);
  private readonly formComponent = viewChild(ShopFormComponent);

  protected readonly isOnboarding = computed(() => !this.auth.activeTenantId());
  protected readonly referenceData = toSignal(this.shops.getReferenceData().pipe(catchError(() => of(null))), { initialValue: undefined });
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  protected register({ profile, logo }: ShopFormSubmit): void {
    this.busy.set(true);
    this.error.set(null);
    const created$: Observable<Shop> = this.isOnboarding()
      ? this.shops.registerFirstShop(profile).pipe(map((result) => result.shop))
      : this.shops.create(profile);

    created$
      .pipe(
        concatMap((shop) =>
          logo
            ? this.shops.uploadLogo(shop.shopId, logo).pipe(
                // The shop exists even if the logo is rejected; it can be uploaded again from the profile page.
                catchError(() => of({ ...shop, logoUrl: null } as Shop)),
              )
            : of(shop),
        ),
      )
      .subscribe({
        next: (shop) => {
          this.busy.set(false);
          this.router.navigate(['/shops', shop.shopId], { queryParams: { registered: 1 } });
        },
        error: (err) => {
          this.busy.set(false);
          const form = this.formComponent()?.form;
          this.error.set(form ? applyServerErrors(form, err) : 'The shop could not be registered.');
        },
      });
  }

  protected cancel(): void {
    if (this.isOnboarding()) {
      this.auth.logout().subscribe({ complete: () => this.router.navigate(['/auth/login']) });
    } else {
      this.router.navigate(['/shops']);
    }
  }
}
