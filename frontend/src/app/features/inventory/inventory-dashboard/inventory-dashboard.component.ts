import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { apiErrorMessage } from '../../billing/billing.models';
import { bucketLabel, formatQuantity, InventoryDashboard, InventoryPermissions, signed, transactionTypeLabel } from '../inventory.models';
import { InventoryService } from '../inventory.service';
import { InventoryNavComponent } from '../shared/inventory-nav.component';

@Component({
  selector: 'app-inventory-dashboard',
  imports: [DatePipe, RouterLink, InventoryNavComponent],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">Inventory</p>
        <h1>Inventory dashboard</h1>
        <p>Stock across warehouses, items running low, and what is waiting for a decision.</p>
      </div>
    </header>
    <app-inventory-nav />

    @if (error()) {
      <p class="ui-alert" role="alert">{{ error() }} <button class="ui-btn ui-btn-secondary" type="button" (click)="load()">Retry</button></p>
    } @else if (data(); as d) {
      @if (!d.inventoryEnabled) {
        <section class="ui-card">
          <div class="ui-empty">
            <strong>Inventory is not tracked for this shop.</strong>
            Orders, fulfillment, invoices and returns work as usual without stock.
            @if (canConfigure()) { <a routerLink="/inventory/settings">Turn on inventory management</a> }
          </div>
        </section>
      }
      <section class="ui-card">
        <h2>Stock position</h2>
        <dl class="inventory-figures">
          <div><dt>Available</dt><dd>{{ qty(available()) }}</dd></div>
          <div><dt>Reserved</dt><dd>{{ qty(d.reservedQuantity) }}</dd></div>
          <div><dt>Damaged</dt><dd>{{ qty(d.damagedQuantity) }}</dd></div>
          <div><dt>Defective</dt><dd>{{ qty(d.defectiveQuantity) }}</dd></div>
          <div><dt>Total</dt><dd>{{ qty(total()) }}</dd></div>
          <div><dt>SKUs in stock</dt><dd>{{ d.stockedSkus }}</dd></div>
          <div><dt>Active warehouses</dt><dd><a routerLink="/inventory/warehouses">{{ d.activeWarehouses }}</a></dd></div>
        </dl>
        <p class="ui-muted">Available is on hand less reserved. Total is on hand plus damaged and defective.</p>
      </section>

      <section class="ui-card">
        <h2>Needs attention</h2>
        <ul class="inventory-attention">
          <li><a routerLink="/inventory/low-stock">{{ d.lowStockCount }} low-stock item{{ d.lowStockCount === 1 ? '' : 's' }}</a></li>
          <li><a routerLink="/inventory/adjustments" [queryParams]="{ status: 'pending_approval' }">{{ d.pendingAdjustments }} adjustment{{ d.pendingAdjustments === 1 ? '' : 's' }} awaiting approval</a></li>
          <li><a routerLink="/inventory/transfers" [queryParams]="{ status: 'pending' }">{{ d.pendingTransfers }} pending transfer{{ d.pendingTransfers === 1 ? '' : 's' }}</a></li>
        </ul>
        @if (d.lowStockItems.length) {
          <table class="ui-table ui-table-stack">
            <caption class="ui-muted">Lowest stock</caption>
            <thead><tr><th>SKU</th><th>Warehouse</th><th class="ui-num">Available</th><th class="ui-num">Minimum</th></tr></thead>
            <tbody>
              @for (item of d.lowStockItems; track item.inventoryStockId) {
                <tr>
                  <td><a routerLink="/inventory/stock" [queryParams]="{ sku: item.productSkuId }">{{ item.skuCode }}</a> {{ item.productName }}</td>
                  <td data-label="Warehouse">{{ item.warehouseName }}</td>
                  <td data-label="Available" class="ui-num">{{ qty(item.availableQuantity) }}</td>
                  <td data-label="Minimum" class="ui-num">{{ item.minimumQuantity === null ? '—' : qty(item.minimumQuantity) }}</td>
                </tr>
              }
            </tbody>
          </table>
        }
      </section>

      <section class="ui-card">
        <h2>Recent movements</h2>
        @if (d.recentTransactions.length) {
          <table class="ui-table ui-table-stack">
            <thead><tr><th>Date</th><th>Type</th><th>SKU</th><th>Warehouse</th><th>Stock</th><th class="ui-num">Change</th><th>Reference</th></tr></thead>
            <tbody>
              @for (t of d.recentTransactions; track t.inventoryTransactionId) {
                <tr>
                  <td>{{ t.transactionDate | date: 'mediumDate' }}</td>
                  <td data-label="Type">{{ typeLabel(t.transactionType) }}</td>
                  <td data-label="SKU">{{ t.skuCode }}</td>
                  <td data-label="Warehouse">{{ t.warehouseName }}</td>
                  <td data-label="Stock">{{ bucket(t.stockBucket) }}</td>
                  <td data-label="Change" class="ui-num">{{ sign(t.quantity) }}</td>
                  <td data-label="Reference">{{ t.referenceNumber ?? '—' }}</td>
                </tr>
              }
            </tbody>
          </table>
          <p><a routerLink="/inventory/history">Full stock history</a></p>
        } @else {
          <div class="ui-empty"><strong>No stock movements yet.</strong>Record opening stock to get started.</div>
        }
      </section>
    } @else {
      <p class="ui-muted" aria-live="polite">Loading inventory…</p>
    }
  `,
  styles: [`
    .inventory-figures { display: grid; grid-template-columns: repeat(auto-fit, minmax(9rem, 1fr)); gap: 1rem; margin: 0; }
    .inventory-figures dt { font-size: .85rem; opacity: .75; }
    .inventory-figures dd { margin: 0; font-size: 1.5rem; font-weight: 600; }
    .inventory-attention { display: flex; flex-wrap: wrap; gap: 1.5rem; padding: 0; list-style: none; }
  `],
})
export class InventoryDashboardComponent {
  private readonly service = inject(InventoryService);
  private readonly auth = inject(AuthenticationService);

  protected readonly data = signal<InventoryDashboard | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly available = computed(() => (this.data()?.onHandQuantity ?? 0) - (this.data()?.reservedQuantity ?? 0));
  protected readonly total = computed(() => {
    const d = this.data();
    return d ? d.onHandQuantity + d.damagedQuantity + d.defectiveQuantity : 0;
  });
  protected readonly canConfigure = computed(() =>
    this.auth.hasPermission(InventoryPermissions.manage) || this.auth.hasPermission(InventoryPermissions.shopSettings));
  protected readonly qty = formatQuantity;
  protected readonly sign = signed;
  protected readonly typeLabel = transactionTypeLabel;
  protected readonly bucket = bucketLabel;

  constructor() {
    this.load();
  }

  protected load(): void {
    this.error.set(null);
    this.service.dashboard().subscribe({
      next: (value) => this.data.set(value),
      error: (error: unknown) => this.error.set(apiErrorMessage(error, 'The inventory dashboard could not be loaded.')),
    });
  }
}
