import { Component, inject, input, signal, viewChild } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { catchError, of, switchMap } from 'rxjs';
import { ShopFormComponent, ShopFormSubmit } from '../shop-form/shop-form.component';
import { ShopService } from '../shop.service';
import { applyServerErrors } from '../shop-validators';

@Component({
  selector: 'app-shop-edit',
  imports: [ShopFormComponent, RouterLink],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">Shops</p>
        <h1>Edit shop</h1>
        <p>Update the shop profile. The logo is managed from the shop page.</p>
      </div>
      <a class="ui-btn ui-btn-secondary" [routerLink]="['/shops', shopId()]">Back to shop</a>
    </header>
    @if (error(); as message) {
      <p class="ui-alert" role="alert">{{ message }}</p>
    }
    @if (shop() && referenceData(); as reference) {
      <app-shop-form [shop]="shop() ?? null" [referenceData]="reference" [busy]="busy()" submitLabel="Save changes" (saved)="save($event)" (cancelled)="back()" />
    } @else if (shop() === null) {
      <p class="ui-alert" role="alert">This shop could not be found.</p>
    } @else {
      <p class="ui-muted">Loading…</p>
    }
  `,
  styles: ':host { display: block; max-width: 960px; }',
})
export class ShopEditComponent {
  private readonly shops = inject(ShopService);
  private readonly router = inject(Router);
  private readonly formComponent = viewChild(ShopFormComponent);

  readonly shopId = input.required<string>();
  protected readonly shop = toSignal(toObservable(this.shopId).pipe(switchMap((id) => this.shops.get(id).pipe(catchError(() => of(null))))));
  protected readonly referenceData = toSignal(this.shops.getReferenceData());
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  protected save({ profile }: ShopFormSubmit): void {
    this.busy.set(true);
    this.error.set(null);
    this.shops.update(this.shopId(), profile).subscribe({
      next: () => this.router.navigate(['/shops', this.shopId()], { queryParams: { saved: 1 } }),
      error: (err) => {
        this.busy.set(false);
        const form = this.formComponent()?.form;
        this.error.set(form ? applyServerErrors(form, err) : 'The shop could not be saved.');
      },
    });
  }

  protected back(): void {
    this.router.navigate(['/shops', this.shopId()]);
  }
}
