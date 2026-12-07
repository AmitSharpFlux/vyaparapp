import { Component, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { catchError, combineLatest, map, of, switchMap } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { ShopPermissions } from '../shop.models';
import { ShopService } from '../shop.service';

@Component({
  selector: 'app-shop-list',
  imports: [RouterLink],
  templateUrl: './shop-list.component.html',
  styleUrl: './shop-list.component.scss',
})
export class ShopListComponent {
  private readonly shopService = inject(ShopService);
  private readonly auth = inject(AuthenticationService);
  private readonly router = inject(Router);

  protected readonly includeInactive = signal(false);
  private readonly reload = signal(0);
  protected readonly canManage = computed(() => this.auth.hasPermission(ShopPermissions.manage));
  protected readonly selecting = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);

  private readonly businessTypes = toSignal(
    this.shopService.getReferenceData().pipe(map((data) => new Map(data.businessTypes.map((type) => [type.code, type.label])))),
    { initialValue: new Map<string, string>() },
  );

  protected readonly shops = toSignal(
    combineLatest([toObservable(this.includeInactive), toObservable(this.reload)]).pipe(
      switchMap(([includeInactive]) => this.shopService.list(includeInactive).pipe(catchError(() => of(null)))),
    ),
  );

  protected businessTypeLabel(code: string | null): string {
    return code ? (this.businessTypes().get(code) ?? code) : '—';
  }

  protected select(shopId: string): void {
    this.selecting.set(shopId);
    this.error.set(null);
    this.shopService.select(shopId).subscribe({
      next: () => {
        this.selecting.set(null);
        this.reload.update((value) => value + 1);
      },
      error: () => {
        this.selecting.set(null);
        this.error.set('The shop could not be selected.');
      },
    });
  }

  protected open(shopId: string): void {
    this.router.navigate(['/shops', shopId]);
  }
}
