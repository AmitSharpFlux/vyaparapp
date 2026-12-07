import { Component, inject, input, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { problemDetail } from '../../../shared/validation/form-validators';
import { ProductSku } from '../../products/product-sku.models';
import { SkuPickerComponent } from '../../products/sku-picker/sku-picker.component';
import { formatMoney, todayIso } from '../../pricing/pricing.models';
import { CustomerPricingService } from '../customer-pricing.service';
import { PRICING_SOURCE_LABELS, PricingSource, quantityRange, ResolvedPrice } from '../customer-pricing.models';

/**
 * What this customer would pay for a SKU and quantity on a date: the final price, the standard price, which rule
 * or list decided it and why. Conflicts are shown, never resolved by picking a price.
 */
@Component({
  selector: 'app-customer-price-preview',
  imports: [ReactiveFormsModule, SkuPickerComponent],
  template: `
    <section class="ui-card">
      <h2>Price preview</h2>
      <p>Check the final price for this customer, as an order or bill will use it.</p>
      <app-sku-picker placeholder="Product, SKU code or barcode" (selected)="choose($event)" />
      <div class="ui-form-grid" style="margin-top: 12px">
        <label class="ui-field">Quantity <input [formControl]="quantity" inputmode="decimal" /></label>
        <label class="ui-field">Date <input type="date" [formControl]="date" /></label>
        <div class="ui-actions" style="align-self: end"><button class="ui-btn" type="button" [disabled]="!sku() || busy()" (click)="preview()">{{ busy() ? 'Checking…' : 'Show price' }}</button></div>
      </div>
      @if (error(); as e) { <p class="ui-alert" role="alert">{{ e }}</p> }
      @if (result(); as r) {
        @if (r.status === 'priced') {
          <dl class="ui-dl" style="margin-top: 16px">
            <div><dt>Final price</dt><dd><strong>{{ money(r.sellingPrice, r.currencyCode ?? 'INR') }}</strong> per unit</dd></div>
            <div><dt>Standard price</dt><dd>{{ money(r.basePrice, r.currencyCode ?? 'INR') }}{{ r.basePriceSource ? ' · ' + label(r.basePriceSource) : '' }}</dd></div>
            <div><dt>Difference</dt><dd>{{ r.discountAmount === null ? '—' : money(r.discountAmount, r.currencyCode ?? 'INR') + ' (' + r.discountPercent + '%)' }}</dd></div>
            <div><dt>Line total</dt><dd>{{ money(r.lineAmount, r.currencyCode ?? 'INR') }}</dd></div>
            <div><dt>Applied</dt><dd><span class="ui-badge">{{ label(r.pricingSource) }}</span>{{ r.appliedRule ? ' · ' + r.appliedRule.description + ' (' + range(r.appliedRule.minQuantity, r.appliedRule.maxQuantity) + ')' : '' }}</dd></div>
          </dl>
        } @else if (r.status === 'conflict') {
          <div class="ui-alert" role="alert" style="margin-top: 16px">
            <strong>Conflicting rules — no price was chosen.</strong> {{ r.message }}
            @for (c of r.conflicts; track c.ruleId) { <div>{{ c.description }} · {{ range(c.minQuantity, c.maxQuantity) }}{{ c.priority ? ' · priority ' + c.priority : '' }}</div> }
          </div>
        } @else {
          <p class="ui-alert" role="alert" style="margin-top: 16px"><strong>No price.</strong> {{ r.message }}</p>
        }
        <details style="margin-top: 8px"><summary>Why this price?</summary><ol>@for (step of r.explanation; track $index) { <li>{{ step }}</li> }</ol></details>
      }
    </section>
  `,
})
export class CustomerPricePreviewComponent {
  readonly customerId = input.required<string>();

  private readonly service = inject(CustomerPricingService);
  protected readonly money = formatMoney;
  protected readonly range = quantityRange;
  protected readonly sku = signal<ProductSku | null>(null);
  protected readonly quantity = new FormControl('1', { nonNullable: true });
  protected readonly date = new FormControl(todayIso(), { nonNullable: true });
  protected readonly result = signal<ResolvedPrice | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly busy = signal(false);

  protected label(source: PricingSource | null): string {
    return source ? PRICING_SOURCE_LABELS[source] : '—';
  }

  protected choose(sku: ProductSku): void {
    this.sku.set(sku);
    this.quantity.setValue(String(sku.minOrderQuantity));
    this.preview();
  }

  protected preview(): void {
    const sku = this.sku();
    const quantity = Number(this.quantity.value);
    if (!sku) return;
    if (!(quantity > 0)) {
      this.error.set('Enter a quantity greater than zero.');
      return;
    }
    this.error.set(null);
    this.busy.set(true);
    this.service.resolve(this.customerId(), [{ productSkuId: sku.productSkuId, quantity }], this.date.value || null).subscribe({
      next: (r) => {
        this.busy.set(false);
        this.result.set(r[0]);
      },
      error: (e) => {
        this.busy.set(false);
        this.error.set(problemDetail(e));
      },
    });
  }
}
