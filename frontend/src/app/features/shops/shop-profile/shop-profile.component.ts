import { Component, computed, inject, input, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { HttpErrorResponse } from '@angular/common/http';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { catchError, combineLatest, map, Observable, of, switchMap } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { Shop, ShopPermissions } from '../shop.models';
import { ShopService } from '../shop.service';

@Component({
  selector: 'app-shop-profile',
  imports: [RouterLink],
  templateUrl: './shop-profile.component.html',
  styleUrl: './shop-profile.component.scss',
})
export class ShopProfileComponent {
  private readonly shops = inject(ShopService);
  private readonly auth = inject(AuthenticationService);
  private readonly route = inject(ActivatedRoute);

  readonly shopId = input.required<string>();
  private readonly reload = signal(0);
  protected readonly canManage = computed(() => this.auth.hasPermission(ShopPermissions.manage));
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly notice = signal<string | null>(this.initialNotice());

  /** Refetched after every action and whenever the active shop changes, so badges stay accurate. */
  protected readonly shop = toSignal(
    combineLatest([toObservable(this.shopId), toObservable(this.reload), toObservable(this.auth.activeShopId)]).pipe(
      switchMap(([id]) => this.shops.get(id).pipe(catchError(() => of(null)))),
    ),
  );

  private readonly referenceData = toSignal(this.shops.getReferenceData());
  protected readonly businessType = computed(() => {
    const code = this.shop()?.businessType;
    return this.referenceData()?.businessTypes.find((type) => type.code === code)?.label ?? code ?? '—';
  });
  protected readonly acceptedLogoTypes = computed(() => this.referenceData()?.allowedLogoContentTypes.join(',') ?? 'image/*');

  protected onLogoSelected(event: Event): void {
    const inputElement = event.target as HTMLInputElement;
    const file = inputElement.files?.[0];
    inputElement.value = '';
    const reference = this.referenceData();
    if (!file || !reference) return;
    if (!reference.allowedLogoContentTypes.includes(file.type)) {
      this.error.set('Choose a PNG, JPEG or WebP image.');
      return;
    }
    if (file.size > reference.maxLogoBytes) {
      this.error.set(`The logo must be ${Math.floor(reference.maxLogoBytes / 1024 / 1024)} MB or smaller.`);
      return;
    }
    this.run(this.shops.uploadLogo(this.shopId(), file), 'Logo updated.');
  }

  protected removeLogo(): void {
    this.run(this.shops.removeLogo(this.shopId()), 'Logo removed.');
  }

  protected toggleActive(shop: Shop): void {
    const message = shop.isActive ? `Deactivate "${shop.shopName}"? Staff will no longer be able to select it.` : null;
    if (message && !confirm(message)) return;
    this.run(this.shops.setActivation(shop.shopId, !shop.isActive), shop.isActive ? 'Shop deactivated.' : 'Shop activated.');
  }

  protected makeDefault(): void {
    this.run(this.shops.setDefault(this.shopId()), 'This is now the default shop.');
  }

  protected selectShop(): void {
    this.run(this.shops.select(this.shopId()).pipe(map(() => null)), 'You are now working in this shop.');
  }

  private run(action: Observable<Shop | null>, success: string): void {
    this.busy.set(true);
    this.error.set(null);
    this.notice.set(null);
    action.subscribe({
      next: () => {
        this.busy.set(false);
        this.notice.set(success);
        this.reload.update((value) => value + 1);
      },
      error: (err: unknown) => {
        this.busy.set(false);
        const problem = err instanceof HttpErrorResponse ? (err.error as { detail?: string; errors?: Record<string, string[]> } | null) : null;
        this.error.set(Object.values(problem?.errors ?? {})[0]?.[0] ?? problem?.detail ?? 'The action could not be completed.');
      },
    });
  }

  private initialNotice(): string | null {
    const params = this.route.snapshot.queryParamMap;
    if (params.has('registered')) return 'Shop registered successfully.';
    if (params.has('saved')) return 'Shop details saved.';
    return null;
  }
}
