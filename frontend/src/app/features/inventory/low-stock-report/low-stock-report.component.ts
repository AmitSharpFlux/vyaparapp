import { Component, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { catchError, map, of, startWith, switchMap } from 'rxjs';
import { formatQuantity, PagedResult, StockLevel, Warehouse } from '../inventory.models';
import { InventoryService } from '../inventory.service';
import { InventoryNavComponent } from '../shared/inventory-nav.component';

type LoadState = { status: 'loading' } | { status: 'error' } | { status: 'ready'; page: PagedResult<StockLevel> };

@Component({
  selector: 'app-low-stock-report',
  imports: [FormsModule, RouterLink, InventoryNavComponent],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">Inventory</p>
        <h1>Low stock</h1>
        <p>SKUs whose available stock is at or below the minimum level set for the warehouse. Set minimum levels from the stock overview.</p>
      </div>
    </header>
    <app-inventory-nav />

    <section class="ui-card">
      <div class="ui-toolbar">
        <label class="ui-field">Warehouse
          <select [ngModel]="warehouseId()" (ngModelChange)="warehouseId.set($event); pageNumber.set(1)">
            <option value="">All</option>
            @for (w of warehouses(); track w.warehouseId) { <option [value]="w.warehouseId">{{ w.warehouseName }}</option> }
          </select>
        </label>
      </div>
      @if (failed()) {
        <p class="ui-alert" role="alert">The report could not be loaded. <button class="ui-btn ui-btn-secondary" type="button" (click)="retry()">Retry</button></p>
      } @else if (page(); as result) {
        @if (result.items.length) {
          <table class="ui-table ui-table-stack" [attr.aria-busy]="loading()">
            <thead><tr><th>SKU</th><th>Warehouse</th><th class="ui-num">Available</th><th class="ui-num">Minimum</th><th class="ui-num">Short by</th>
              <th class="ui-num">Reserved</th><th class="ui-num">Damaged</th><th class="ui-num">Defective</th></tr></thead>
            <tbody>
              @for (row of result.items; track row.inventoryStockId) {
                <tr>
                  <td><a routerLink="/inventory/stock" [queryParams]="{ sku: row.productSkuId }">{{ row.skuCode }}</a> {{ row.productName }}</td>
                  <td data-label="Warehouse">{{ row.warehouseName }}</td>
                  <td data-label="Available" class="ui-num"><strong>{{ qty(row.availableQuantity) }}</strong></td>
                  <td data-label="Minimum" class="ui-num">{{ qty(row.minimumQuantity ?? 0) }}</td>
                  <td data-label="Short by" class="ui-num">{{ qty(shortBy(row)) }}</td>
                  <td data-label="Reserved" class="ui-num">{{ qty(row.reservedQuantity) }}</td>
                  <td data-label="Damaged" class="ui-num">{{ qty(row.damagedQuantity) }}</td>
                  <td data-label="Defective" class="ui-num">{{ qty(row.defectiveQuantity) }}</td>
                </tr>
              }
            </tbody>
          </table>
          <div class="ui-pager">
            <span>{{ result.totalCount }} item{{ result.totalCount === 1 ? '' : 's' }} low · page {{ result.page }} of {{ result.totalPages || 1 }}</span>
            <div class="ui-actions">
              <button class="ui-btn ui-btn-secondary" type="button" [disabled]="result.page <= 1" (click)="pageNumber.set(result.page - 1)">Previous</button>
              <button class="ui-btn ui-btn-secondary" type="button" [disabled]="result.page >= result.totalPages" (click)="pageNumber.set(result.page + 1)">Next</button>
            </div>
          </div>
        } @else {
          <div class="ui-empty"><strong>Nothing is running low.</strong>Items appear here when available stock reaches their minimum level.</div>
        }
      } @else {
        <p class="ui-muted" aria-live="polite">Loading report…</p>
      }
    </section>
  `,
})
export class LowStockReportComponent {
  private readonly service = inject(InventoryService);

  protected readonly qty = formatQuantity;
  protected readonly warehouses = signal<Warehouse[]>([]);
  protected readonly warehouseId = signal('');
  protected readonly pageNumber = signal(1);
  private readonly refreshCount = signal(0);
  private readonly state = toSignal(
    toObservable(computed(() => ({ warehouseId: this.warehouseId(), page: this.pageNumber(), refresh: this.refreshCount() }))).pipe(
      switchMap(({ warehouseId, page }) =>
        this.service.lowStock(warehouseId || undefined, page, 50).pipe(
          map((result): LoadState => ({ status: 'ready', page: result })),
          catchError(() => of<LoadState>({ status: 'error' })),
          startWith<LoadState>({ status: 'loading' }),
        ),
      ),
    ),
    { initialValue: { status: 'loading' } as LoadState },
  );
  protected readonly loading = computed(() => this.state().status === 'loading');
  protected readonly failed = computed(() => this.state().status === 'error');
  protected readonly page = computed(() => {
    const state = this.state();
    return state.status === 'ready' ? state.page : null;
  });

  constructor() {
    this.service.warehouses().subscribe({ next: (list) => this.warehouses.set(list), error: () => this.warehouses.set([]) });
  }

  protected shortBy(row: StockLevel): number {
    return Math.max(0, (row.minimumQuantity ?? 0) - row.availableQuantity);
  }

  protected retry(): void {
    this.refreshCount.update((value) => value + 1);
  }
}
