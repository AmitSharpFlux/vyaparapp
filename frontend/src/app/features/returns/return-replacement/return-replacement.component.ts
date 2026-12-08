import { DecimalPipe } from '@angular/common';
import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { apiErrorMessage } from '../../billing/billing.models';
import { ProductSku } from '../../products/product-sku.models';
import { SkuPickerComponent } from '../../products/sku-picker/sku-picker.component';
import { SalesReturn } from '../returns.models';
import { ReturnsService } from '../returns.service';

interface ReplacementLine {
  sku: ProductSku;
  quantity: number;
}

/**
 * Replacement management: choose replacement SKUs and quantities. A draft order is created and priced by the normal
 * order workflow; the unsettled return value is applied to it as customer credit, and any price difference is paid
 * on the replacement invoice.
 */
@Component({
  selector: 'app-return-replacement',
  imports: [DecimalPipe, FormsModule, RouterLink, SkuPickerComponent],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">Sales return</p>
        <h1>Replacement for {{ current()?.returnNumber }}</h1>
        <p>The replacement becomes a draft order for the same customer, priced with today's prices and GST.</p>
      </div>
      <div class="ui-actions"><a class="ui-btn ui-btn-secondary" [routerLink]="['/returns', salesReturnId]">Back to return</a></div>
    </header>
    @if (error()) { <p class="ui-alert" role="alert">{{ error() }}</p> }
    @if (current(); as r) {
      <section class="ui-card">
        <dl class="ui-figures">
          <div><dt>Returned items</dt><dd>{{ returnedSummary(r) }}</dd></div>
          <div class="ui-figure-due"><dt>Value available</dt><dd>₹{{ r.unresolvedAmount | number: '1.2-2' }}</dd></div>
        </dl>
        <h2>Replacement items</h2>
        <app-sku-picker placeholder="Replacement product, SKU code or barcode" (selected)="add($event)" />
        @if (lines().length) {
          <table class="ui-table ui-table-stack">
            <thead><tr><th>SKU</th><th>Quantity</th><th></th></tr></thead>
            <tbody>
              @for (line of lines(); track line.sku.productSkuId) {
                <tr>
                  <td>{{ line.sku.product.productName }} <div class="ui-muted">{{ line.sku.skuCode }} · {{ line.sku.packagingName }}</div></td>
                  <td data-label="Quantity"><input type="number" min="0" step="any" [attr.aria-label]="'Quantity of ' + line.sku.skuCode" [(ngModel)]="line.quantity" /></td>
                  <td><button class="ui-btn ui-btn-secondary" type="button" (click)="remove(line)">Remove</button></td>
                </tr>
              }
            </tbody>
          </table>
        }
        <div class="ui-form-grid">
          <label class="ui-field">Fulfilment
            <select name="fulfillment" [(ngModel)]="fulfillmentType">
              <option value="collection">Collection</option>
              <option value="delivery">Delivery</option>
            </select>
          </label>
          <label class="ui-field">Expected date<input type="date" name="expected" [(ngModel)]="expectedDate" /></label>
          <label class="ui-field ui-span-all">Remarks<input name="remarks" maxlength="1000" [(ngModel)]="remarks" /></label>
        </div>
        <p class="ui-muted">If the replacement costs more than the value available, the customer pays the difference on the replacement invoice. If it costs less, the rest of the return stays open for a refund or credit.</p>
        <div class="ui-actions"><button class="ui-btn" type="button" [disabled]="busy() || !valid()" (click)="submit(r)">Create replacement order</button></div>
      </section>
    }
  `,
})
export class ReturnReplacementComponent {
  private readonly service = inject(ReturnsService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly salesReturnId = inject(ActivatedRoute).snapshot.paramMap.get('salesReturnId') ?? '';

  protected readonly current = signal<SalesReturn | null>(null);
  protected readonly lines = signal<ReplacementLine[]>([]);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected fulfillmentType: 'collection' | 'delivery' = 'collection';
  protected expectedDate = '';
  protected remarks = '';

  constructor() {
    this.service.get(this.salesReturnId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (value) => this.current.set(value),
      error: (error: unknown) => this.error.set(apiErrorMessage(error, 'The return could not be loaded.')),
    });
  }

  protected add(sku: ProductSku): void {
    if (this.lines().some((x) => x.sku.productSkuId === sku.productSkuId)) return;
    this.lines.update((lines) => [...lines, { sku, quantity: 1 }]);
  }

  protected remove(line: ReplacementLine): void {
    this.lines.update((lines) => lines.filter((x) => x !== line));
  }

  protected valid(): boolean {
    return this.lines().length > 0 && this.lines().every((x) => Number(x.quantity) > 0);
  }

  protected returnedSummary(r: SalesReturn): string {
    return r.items.map((x) => `${x.quantity} × ${x.productName}`).join(', ');
  }

  protected submit(r: SalesReturn): void {
    if (!this.valid()) return;
    this.busy.set(true);
    this.error.set(null);
    this.service
      .replace(r.salesReturnId, {
        items: this.lines().map((x) => ({ productSkuId: x.sku.productSkuId, quantity: Number(x.quantity) })),
        fulfillmentType: this.fulfillmentType,
        expectedFulfillmentDate: this.expectedDate || null,
        remarks: this.remarks.trim() || null,
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.busy.set(false);
          void this.router.navigate(['/returns', r.salesReturnId]);
        },
        error: (error: unknown) => {
          this.busy.set(false);
          this.error.set(apiErrorMessage(error, 'The replacement could not be created.'));
        },
      });
  }
}
