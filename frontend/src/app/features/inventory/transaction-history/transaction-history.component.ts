import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { catchError, map, of, startWith, switchMap } from 'rxjs';
import {
  bucketLabel,
  formatQuantity,
  InventoryTransaction,
  PagedResult,
  signed,
  TRANSACTION_TYPES,
  TransactionSearch,
  TransactionType,
  transactionTypeLabel,
  Warehouse,
} from '../inventory.models';
import { InventoryService } from '../inventory.service';
import { InventoryNavComponent } from '../shared/inventory-nav.component';

type LoadState = { status: 'loading' } | { status: 'error' } | { status: 'ready'; page: PagedResult<InventoryTransaction> };

@Component({
  selector: 'app-transaction-history',
  imports: [DatePipe, DecimalPipe, ReactiveFormsModule, RouterLink, InventoryNavComponent],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">Inventory</p>
        <h1>Stock history</h1>
        <p>Every stock movement with the quantity before and after it. Entries cannot be edited or deleted; corrections are new entries.</p>
      </div>
    </header>
    <app-inventory-nav />

    <section class="ui-card">
      <form [formGroup]="form" (ngSubmit)="applyFilters()" class="ui-toolbar">
        <label class="ui-field">Type
          <select formControlName="transactionType">
            <option value="">All</option>
            @for (t of types; track t.value) { <option [value]="t.value">{{ t.label }}</option> }
          </select>
        </label>
        <label class="ui-field">Warehouse
          <select formControlName="warehouseId">
            <option value="">All</option>
            @for (w of warehouses(); track w.warehouseId) { <option [value]="w.warehouseId">{{ w.warehouseName }}</option> }
          </select>
        </label>
        <label class="ui-field">From<input type="date" formControlName="fromDate" /></label>
        <label class="ui-field">To<input type="date" formControlName="toDate" /></label>
        <div class="ui-actions">
          <button class="ui-btn ui-btn-secondary" type="submit">Apply filters</button>
          <button class="ui-btn ui-btn-secondary" type="button" (click)="clearFilters()">Clear</button>
        </div>
      </form>
      @if (scope()) { <p class="ui-muted">Showing {{ scope() }}. <a routerLink="/inventory/history">Show all</a></p> }

      @if (failed()) {
        <p class="ui-alert" role="alert">History could not be loaded. <button class="ui-btn ui-btn-secondary" type="button" (click)="retry()">Retry</button></p>
      } @else if (page(); as result) {
        @if (result.items.length) {
          <table class="ui-table ui-table-stack" [attr.aria-busy]="loading()">
            <thead>
              <tr><th>#</th><th>Date</th><th>Type</th><th>SKU</th><th>Warehouse</th><th>Stock</th><th class="ui-num">Before</th>
                <th class="ui-num">Change</th><th class="ui-num">After</th><th class="ui-num">Cost</th><th>Reference</th><th>By</th></tr>
            </thead>
            <tbody>
              @for (t of result.items; track t.inventoryTransactionId) {
                <tr>
                  <td>{{ t.sequenceNumber }}</td>
                  <td data-label="Date">{{ t.transactionDate | date: 'mediumDate' }}</td>
                  <td data-label="Type">{{ typeLabel(t.transactionType) }}</td>
                  <td data-label="SKU">{{ t.skuCode }} <span class="ui-muted">{{ t.productName }}</span></td>
                  <td data-label="Warehouse">{{ t.warehouseName }}</td>
                  <td data-label="Stock">{{ bucket(t.stockBucket) }}</td>
                  <td data-label="Before" class="ui-num">{{ qty(t.previousQuantity) }}</td>
                  <td data-label="Change" class="ui-num" [class.inventory-out]="t.quantity < 0">{{ sign(t.quantity) }}</td>
                  <td data-label="After" class="ui-num">{{ qty(t.updatedQuantity) }}</td>
                  <td data-label="Cost" class="ui-num">{{ t.unitCost === null ? '—' : (t.unitCost | number: '1.2-4') }}</td>
                  <td data-label="Reference">
                    @if (t.orderId) { <a [routerLink]="['/orders', t.orderId]">{{ t.referenceNumber ?? 'Order' }}</a> }
                    @else if (t.salesReturnId) { <a [routerLink]="['/returns', t.salesReturnId]">{{ t.referenceNumber ?? 'Return' }}</a> }
                    @else { {{ t.referenceNumber ?? '—' }} }
                    @if (t.remarks) { <br /><span class="ui-muted">{{ t.remarks }}</span> }
                  </td>
                  <td data-label="By">{{ t.createdByName }}<br /><span class="ui-muted">{{ t.createdAt | date: 'short' }}</span></td>
                </tr>
              }
            </tbody>
          </table>
          <div class="ui-pager">
            <span>{{ result.totalCount }} movement{{ result.totalCount === 1 ? '' : 's' }} · page {{ result.page }} of {{ result.totalPages || 1 }}</span>
            <div class="ui-actions">
              <button class="ui-btn ui-btn-secondary" type="button" [disabled]="result.page <= 1 || loading()" (click)="setPage(result.page - 1)">Previous</button>
              <button class="ui-btn ui-btn-secondary" type="button" [disabled]="result.page >= result.totalPages || loading()" (click)="setPage(result.page + 1)">Next</button>
            </div>
          </div>
        } @else {
          <div class="ui-empty"><strong>No stock movements found.</strong></div>
        }
      } @else {
        <p class="ui-muted" aria-live="polite">Loading history…</p>
      }
    </section>
  `,
  styles: [`.inventory-out { color: var(--ui-danger, #b00020); }`],
})
export class TransactionHistoryComponent {
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly service = inject(InventoryService);
  private readonly query = inject(ActivatedRoute).snapshot.queryParamMap;

  protected readonly types = TRANSACTION_TYPES;
  protected readonly typeLabel = transactionTypeLabel;
  protected readonly bucket = bucketLabel;
  protected readonly qty = formatQuantity;
  protected readonly sign = signed;
  protected readonly warehouses = signal<Warehouse[]>([]);

  /** Links from a SKU, order or return narrow the history to it. */
  private readonly fixed = {
    productSkuId: this.query.get('productSkuId') ?? undefined,
    orderId: this.query.get('orderId') ?? undefined,
    salesReturnId: this.query.get('salesReturnId') ?? undefined,
  };
  protected readonly scope = computed(() =>
    this.fixed.productSkuId ? 'one SKU' : this.fixed.orderId ? 'one order' : this.fixed.salesReturnId ? 'one return' : null);

  protected readonly form = this.fb.group({ transactionType: '', warehouseId: '', fromDate: '', toDate: '' });
  protected readonly criteria = signal<TransactionSearch>({ ...this.fixed, page: 1, pageSize: 50 });
  private readonly refreshCount = signal(0);
  private readonly state = toSignal(
    toObservable(computed(() => ({ criteria: this.criteria(), refresh: this.refreshCount() }))).pipe(
      switchMap(({ criteria }) =>
        this.service.transactions(criteria).pipe(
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

  constructor() {
    this.service.warehouses(true).subscribe({ next: (list) => this.warehouses.set(list), error: () => this.warehouses.set([]) });
  }

  protected applyFilters(): void {
    const value = this.form.getRawValue();
    this.criteria.set({
      ...this.fixed,
      transactionType: (value.transactionType || undefined) as TransactionType | undefined,
      warehouseId: value.warehouseId || undefined,
      fromDate: value.fromDate || undefined,
      toDate: value.toDate || undefined,
      page: 1,
      pageSize: 50,
    });
  }

  protected clearFilters(): void {
    this.form.reset();
    this.applyFilters();
  }

  protected setPage(page: number): void {
    this.criteria.update((value) => ({ ...value, page }));
  }

  protected retry(): void {
    this.refreshCount.update((value) => value + 1);
  }
}
