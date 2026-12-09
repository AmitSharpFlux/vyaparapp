import { Component, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { catchError, map, of, startWith, switchMap } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { apiErrorMessage } from '../../billing/billing.models';
import { formatQuantity, InventoryPermissions, PagedResult, SkuStock, StockLevel, StockSearch, Warehouse } from '../inventory.models';
import { InventoryService } from '../inventory.service';
import { InventoryNavComponent } from '../shared/inventory-nav.component';

type LoadState = { status: 'loading' } | { status: 'error' } | { status: 'ready'; page: PagedResult<StockLevel> };

@Component({
  selector: 'app-stock-overview',
  imports: [ReactiveFormsModule, RouterLink, InventoryNavComponent],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">Inventory</p>
        <h1>Stock overview</h1>
        <p>Stock per SKU and warehouse. Available is on hand less reserved; total includes damaged and defective stock.</p>
      </div>
      <div class="ui-actions">
        @if (can(permissions.stockIn)) { <a class="ui-btn" routerLink="/inventory/stock-in">+ Stock in</a> }
        @if (can(permissions.adjust)) { <a class="ui-btn ui-btn-secondary" routerLink="/inventory/adjustments">Adjust</a> }
      </div>
    </header>
    <app-inventory-nav />

    @if (detail(); as sku) {
      <section class="ui-card" aria-labelledby="sku-detail-title">
        <header class="ui-toolbar">
          <h2 id="sku-detail-title">{{ sku.skuCode }} · {{ sku.productName }}</h2>
          <div class="ui-actions">
            <a class="ui-btn ui-btn-secondary" routerLink="/inventory/history" [queryParams]="{ productSkuId: sku.productSkuId }">History</a>
            <button class="ui-btn ui-btn-secondary" type="button" (click)="closeDetail()">Close</button>
          </div>
        </header>
        <table class="ui-table ui-table-stack">
          <thead>
            <tr><th>Warehouse</th><th class="ui-num">Available</th><th class="ui-num">Reserved</th><th class="ui-num">On hand</th>
              <th class="ui-num">Damaged</th><th class="ui-num">Defective</th><th class="ui-num">Total</th><th class="ui-num">Minimum</th></tr>
          </thead>
          <tbody>
            @for (row of sku.warehouses; track row.inventoryStockId) {
              <tr [class.inventory-low]="row.isLowStock">
                <td>{{ row.warehouseName }}</td>
                <td data-label="Available" class="ui-num">{{ qty(row.availableQuantity) }}</td>
                <td data-label="Reserved" class="ui-num">{{ qty(row.reservedQuantity) }}</td>
                <td data-label="On hand" class="ui-num">{{ qty(row.onHandQuantity) }}</td>
                <td data-label="Damaged" class="ui-num">{{ qty(row.damagedQuantity) }}</td>
                <td data-label="Defective" class="ui-num">{{ qty(row.defectiveQuantity) }}</td>
                <td data-label="Total" class="ui-num">{{ qty(row.totalQuantity) }}</td>
                <td data-label="Minimum" class="ui-num">
                  @if (can(permissions.manage)) {
                    <input class="inventory-threshold" type="number" min="0" step="any" [value]="row.minimumQuantity ?? ''"
                           (change)="thresholds[row.warehouseId] = $any($event.target).value"
                           [attr.aria-label]="'Minimum stock in ' + row.warehouseName" />
                  } @else {
                    {{ row.minimumQuantity === null ? '—' : qty(row.minimumQuantity) }}
                  }
                </td>
              </tr>
            } @empty {
              <tr><td colspan="8" class="ui-muted">No stock recorded for this SKU yet.</td></tr>
            }
          </tbody>
          @if (sku.warehouses.length > 1) {
            <tfoot>
              <tr><th>All warehouses</th><td class="ui-num">{{ qty(sku.availableQuantity) }}</td><td class="ui-num">{{ qty(sku.reservedQuantity) }}</td>
                <td class="ui-num">{{ qty(sku.onHandQuantity) }}</td><td class="ui-num">{{ qty(sku.damagedQuantity) }}</td>
                <td class="ui-num">{{ qty(sku.defectiveQuantity) }}</td><td class="ui-num">{{ qty(sku.totalQuantity) }}</td><td></td></tr>
            </tfoot>
          }
        </table>
        @if (can(permissions.manage) && sku.warehouses.length) {
          <div class="ui-actions">
            <button class="ui-btn" type="button" [disabled]="saving()" (click)="saveThresholds(sku)">Save minimum levels</button>
            <span class="ui-muted">Leave empty for no low-stock alert.</span>
          </div>
        }
        @if (detailMessage()) { <p class="ui-muted" role="status">{{ detailMessage() }}</p> }
        @if (detailError()) { <p class="ui-alert" role="alert">{{ detailError() }}</p> }
      </section>
    }

    <section class="ui-card">
      <form [formGroup]="form" (ngSubmit)="applyFilters()" class="ui-toolbar">
        <label class="ui-field">Search<input formControlName="search" placeholder="Product or SKU code" /></label>
        <label class="ui-field">Warehouse
          <select formControlName="warehouseId">
            <option value="">All</option>
            @for (w of warehouses(); track w.warehouseId) { <option [value]="w.warehouseId">{{ w.warehouseName }}</option> }
          </select>
        </label>
        <label class="ui-check"><input type="checkbox" formControlName="lowStockOnly" /> Low stock only</label>
        <label class="ui-check"><input type="checkbox" formControlName="inStockOnly" /> Hide empty rows</label>
        <div class="ui-actions">
          <button class="ui-btn ui-btn-secondary" type="submit">Apply filters</button>
        </div>
      </form>

      @if (failed()) {
        <p class="ui-alert" role="alert">Stock could not be loaded. <button class="ui-btn ui-btn-secondary" type="button" (click)="retry()">Retry</button></p>
      } @else if (page(); as result) {
        @if (result.items.length) {
          <table class="ui-table ui-table-stack" [attr.aria-busy]="loading()">
            <thead>
              <tr><th>SKU</th><th>Warehouse</th><th class="ui-num">Available</th><th class="ui-num">Reserved</th><th class="ui-num">Damaged</th>
                <th class="ui-num">Defective</th><th class="ui-num">Total</th><th>Status</th></tr>
            </thead>
            <tbody>
              @for (row of result.items; track row.inventoryStockId) {
                <tr [class.inventory-low]="row.isLowStock">
                  <td><button class="ui-link" type="button" (click)="openDetail(row.productSkuId)">{{ row.skuCode }}</button> {{ row.productName }}
                    @if (row.variantName) { · {{ row.variantName }} } <span class="ui-muted">({{ row.unitName }})</span></td>
                  <td data-label="Warehouse">{{ row.warehouseName }}</td>
                  <td data-label="Available" class="ui-num">{{ qty(row.availableQuantity) }}</td>
                  <td data-label="Reserved" class="ui-num">{{ qty(row.reservedQuantity) }}</td>
                  <td data-label="Damaged" class="ui-num">{{ qty(row.damagedQuantity) }}</td>
                  <td data-label="Defective" class="ui-num">{{ qty(row.defectiveQuantity) }}</td>
                  <td data-label="Total" class="ui-num">{{ qty(row.totalQuantity) }}</td>
                  <td data-label="Status">
                    @if (row.availableQuantity < 0) { <span class="ui-badge ui-badge-danger">Negative</span> }
                    @else if (row.isLowStock) { <span class="ui-badge ui-badge-gold">Low</span> }
                    @else { <span class="ui-badge">OK</span> }
                  </td>
                </tr>
              }
            </tbody>
          </table>
          <div class="ui-pager">
            <span>{{ result.totalCount }} row{{ result.totalCount === 1 ? '' : 's' }} · page {{ result.page }} of {{ result.totalPages || 1 }}</span>
            <div class="ui-actions">
              <button class="ui-btn ui-btn-secondary" type="button" [disabled]="result.page <= 1 || loading()" (click)="setPage(result.page - 1)">Previous</button>
              <button class="ui-btn ui-btn-secondary" type="button" [disabled]="result.page >= result.totalPages || loading()" (click)="setPage(result.page + 1)">Next</button>
            </div>
          </div>
        } @else {
          <div class="ui-empty"><strong>No stock found.</strong>Record opening stock or a stock-in, or change the filters.</div>
        }
      } @else {
        <p class="ui-muted" aria-live="polite">Loading stock…</p>
      }
    </section>
  `,
  styles: [`.inventory-low td:first-child { border-left: 3px solid var(--ui-gold, #c90); } .inventory-threshold { width: 6rem; text-align: right; }`],
})
export class StockOverviewComponent {
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly service = inject(InventoryService);
  private readonly auth = inject(AuthenticationService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  protected readonly permissions = InventoryPermissions;
  protected readonly can = (code: string) => this.auth.hasPermission(code);
  protected readonly qty = formatQuantity;

  protected readonly warehouses = signal<Warehouse[]>([]);
  private readonly initialWarehouse = this.route.snapshot.queryParamMap.get('warehouse') ?? '';
  protected readonly form = this.fb.group({ search: '', warehouseId: this.initialWarehouse, lowStockOnly: false, inStockOnly: true });
  protected readonly criteria = signal<StockSearch>({ warehouseId: this.initialWarehouse || undefined, inStockOnly: true, page: 1, pageSize: 50 });
  private readonly refreshCount = signal(0);
  private readonly state = toSignal(
    toObservable(computed(() => ({ criteria: this.criteria(), refresh: this.refreshCount() }))).pipe(
      switchMap(({ criteria }) =>
        this.service.stock(criteria).pipe(
          map((page): LoadState => ({ status: 'ready', page })),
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

  protected readonly detail = signal<SkuStock | null>(null);
  protected readonly detailError = signal<string | null>(null);
  protected readonly detailMessage = signal<string | null>(null);
  protected readonly saving = signal(false);
  protected thresholds: Record<string, string> = {};

  constructor() {
    this.service.warehouses(true).subscribe({ next: (list) => this.warehouses.set(list), error: () => this.warehouses.set([]) });
    const sku = this.route.snapshot.queryParamMap.get('sku');
    if (sku) this.openDetail(sku);
  }

  protected applyFilters(): void {
    const value = this.form.getRawValue();
    this.criteria.set({
      search: value.search.trim() || undefined,
      warehouseId: value.warehouseId || undefined,
      lowStockOnly: value.lowStockOnly || undefined,
      inStockOnly: value.inStockOnly || undefined,
      page: 1,
      pageSize: 50,
    });
  }

  protected setPage(page: number): void {
    this.criteria.update((value) => ({ ...value, page }));
  }

  protected retry(): void {
    this.refreshCount.update((value) => value + 1);
  }

  protected openDetail(productSkuId: string): void {
    this.detailError.set(null);
    this.detailMessage.set(null);
    this.thresholds = {};
    void this.router.navigate([], { relativeTo: this.route, queryParams: { sku: productSkuId }, replaceUrl: true });
    this.service.skuStock(productSkuId).subscribe({
      next: (value) => this.detail.set(value),
      error: (error: unknown) => this.detailError.set(apiErrorMessage(error, 'The SKU stock could not be loaded.')),
    });
  }

  protected closeDetail(): void {
    this.detail.set(null);
    void this.router.navigate([], { relativeTo: this.route, queryParams: {}, replaceUrl: true });
  }

  protected saveThresholds(sku: SkuStock): void {
    const items = Object.entries(this.thresholds).map(([warehouseId, raw]) => ({
      productSkuId: sku.productSkuId,
      warehouseId,
      minimumQuantity: raw === '' ? null : Number(raw),
    }));
    if (!items.length) {
      this.detailMessage.set('No changes to save.');
      return;
    }
    if (items.some((x) => x.minimumQuantity !== null && (!Number.isFinite(x.minimumQuantity) || x.minimumQuantity < 0))) {
      this.detailError.set('Minimum levels must be zero or more.');
      return;
    }
    this.saving.set(true);
    this.detailError.set(null);
    this.service.setThresholds(items).subscribe({
      next: () => {
        this.saving.set(false);
        this.detailMessage.set('Minimum levels saved.');
        this.retry();
        this.openDetail(sku.productSkuId);
        this.detailMessage.set('Minimum levels saved.');
      },
      error: (error: unknown) => {
        this.saving.set(false);
        this.detailError.set(apiErrorMessage(error, 'The minimum levels could not be saved.'));
      },
    });
  }
}
