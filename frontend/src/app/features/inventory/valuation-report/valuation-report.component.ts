import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { apiErrorMessage } from '../../billing/billing.models';
import { formatQuantity, today, Valuation, Warehouse } from '../inventory.models';
import { InventoryService } from '../inventory.service';
import { InventoryNavComponent } from '../shared/inventory-nav.component';

@Component({
  selector: 'app-valuation-report',
  imports: [DatePipe, DecimalPipe, FormsModule, InventoryNavComponent],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">Inventory</p>
        <h1>Stock valuation</h1>
        <p>Sellable stock valued at cost, by FIFO and by weighted average. Selling prices are not used. Damaged and defective stock is not valued.</p>
      </div>
    </header>
    <app-inventory-nav />

    <section class="ui-card">
      <form class="ui-toolbar" (ngSubmit)="load()">
        <label class="ui-field">Warehouse
          <select name="warehouseId" [(ngModel)]="warehouseId">
            <option value="">All</option>
            @for (w of warehouses(); track w.warehouseId) { <option [value]="w.warehouseId">{{ w.warehouseName }}</option> }
          </select>
        </label>
        <label class="ui-field">As of<input type="date" name="asOf" [(ngModel)]="asOf" [max]="maxDate" /></label>
        <div class="ui-actions"><button class="ui-btn ui-btn-secondary" type="submit">Show</button></div>
      </form>

      @if (error()) {
        <p class="ui-alert" role="alert">{{ error() }}</p>
      } @else if (data(); as v) {
        <dl class="inventory-figures">
          <div><dt>Value ({{ v.method === 'fifo' ? 'FIFO' : 'weighted average' }}, shop method)</dt><dd>₹{{ v.totalValue | number: '1.2-2' }}</dd></div>
          <div><dt>FIFO</dt><dd>₹{{ v.totalFifoValue | number: '1.2-2' }}</dd></div>
          <div><dt>Weighted average</dt><dd>₹{{ v.totalWeightedAverageValue | number: '1.2-2' }}</dd></div>
          <div><dt>Quantity</dt><dd>{{ qty(v.totalQuantity) }}</dd></div>
        </dl>
        <p class="ui-muted">As of {{ v.asOf | date: 'mediumDate' }}.</p>
        @if (v.rows.length) {
          <table class="ui-table ui-table-stack">
            <thead><tr><th>SKU</th><th>Warehouse</th><th class="ui-num">Quantity</th><th class="ui-num">Unit cost</th>
              <th class="ui-num">FIFO value</th><th class="ui-num">Weighted avg. value</th><th class="ui-num">Value</th></tr></thead>
            <tbody>
              @for (r of v.rows; track r.productSkuId + r.warehouseId) {
                <tr>
                  <td>{{ r.skuCode }} <span class="ui-muted">{{ r.productName }}</span></td>
                  <td data-label="Warehouse">{{ r.warehouseName }}</td>
                  <td data-label="Quantity" class="ui-num">{{ qty(r.quantity) }}</td>
                  <td data-label="Unit cost" class="ui-num">{{ r.unitCost | number: '1.2-4' }}</td>
                  <td data-label="FIFO value" class="ui-num">{{ r.fifoValue | number: '1.2-2' }}</td>
                  <td data-label="Weighted avg. value" class="ui-num">{{ r.weightedAverageValue | number: '1.2-2' }}</td>
                  <td data-label="Value" class="ui-num"><strong>{{ r.value | number: '1.2-2' }}</strong></td>
                </tr>
              }
            </tbody>
          </table>
        } @else {
          <div class="ui-empty"><strong>No stock to value on this date.</strong></div>
        }
      } @else {
        <p class="ui-muted" aria-live="polite">Calculating valuation…</p>
      }
    </section>
  `,
  styles: [`
    .inventory-figures { display: grid; grid-template-columns: repeat(auto-fit, minmax(11rem, 1fr)); gap: 1rem; margin: 1rem 0 0; }
    .inventory-figures dt { font-size: .85rem; opacity: .75; }
    .inventory-figures dd { margin: 0; font-size: 1.4rem; font-weight: 600; }
  `],
})
export class ValuationReportComponent {
  private readonly service = inject(InventoryService);

  protected readonly qty = formatQuantity;
  protected readonly maxDate = today();
  protected readonly warehouses = signal<Warehouse[]>([]);
  protected readonly data = signal<Valuation | null>(null);
  protected readonly error = signal<string | null>(null);
  protected warehouseId = '';
  protected asOf = today();

  constructor() {
    this.service.warehouses(true).subscribe({ next: (list) => this.warehouses.set(list), error: () => this.warehouses.set([]) });
    this.load();
  }

  protected load(): void {
    this.error.set(null);
    this.data.set(null);
    this.service.valuation(this.warehouseId || undefined, this.asOf || undefined).subscribe({
      next: (value) => this.data.set(value),
      error: (error: unknown) => this.error.set(apiErrorMessage(error, 'The valuation could not be calculated.')),
    });
  }
}
