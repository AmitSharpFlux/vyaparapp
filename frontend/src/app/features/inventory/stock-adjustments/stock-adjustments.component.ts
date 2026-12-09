import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { catchError, map, of, startWith, switchMap } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { apiErrorMessage } from '../../billing/billing.models';
import {
  ADJUSTMENT_TYPES,
  adjustmentChange,
  AdjustmentType,
  adjustmentTypeLabel,
  bucketLabel,
  DocumentSearch,
  formatQuantity,
  InventoryPermissions,
  needsApproval,
  PagedResult,
  signed,
  SkuChoice,
  StockAdjustment,
  statusBadge,
  statusLabel,
  Warehouse,
} from '../inventory.models';
import { InventoryService } from '../inventory.service';
import { InventoryNavComponent } from '../shared/inventory-nav.component';
import { SkuPickerComponent } from '../shared/sku-picker.component';

type LoadState = { status: 'loading' } | { status: 'error' } | { status: 'ready'; page: PagedResult<StockAdjustment> };
type Bucket = 'on_hand' | 'damaged' | 'defective';
type Decision = 'approve' | 'reject' | 'cancel';

@Component({
  selector: 'app-stock-adjustments',
  imports: [DatePipe, FormsModule, InventoryNavComponent, SkuPickerComponent],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">Inventory</p>
        <h1>Stock adjustments</h1>
        <p>Correct stock after a physical count, write off losses, or mark stock damaged or defective. Every change is kept in the history.</p>
      </div>
    </header>
    <app-inventory-nav />

    @if (can(permissions.adjust)) {
      <form class="ui-card" (ngSubmit)="save()" aria-labelledby="adjust-title">
        <h2 id="adjust-title">New adjustment</h2>
        <div class="ui-form-grid">
          <label class="ui-field">Warehouse
            <select name="warehouseId" [ngModel]="warehouseId()" (ngModelChange)="warehouseId.set($event); loadCurrent()">
              @for (w of warehouses(); track w.warehouseId) { <option [value]="w.warehouseId">{{ w.warehouseName }}</option> }
            </select>
          </label>
          <div class="ui-field">SKU
            <app-sku-picker label="SKU to adjust" [selected]="sku()" (picked)="sku.set($event); loadCurrent()" />
          </div>
          <label class="ui-field">Adjustment
            <select name="adjustmentType" [ngModel]="type()" (ngModelChange)="type.set($event)">
              @for (t of types; track t.value) { <option [value]="t.value">{{ t.label }}</option> }
            </select>
          </label>
          @if (type() === 'physical_count' || type() === 'increase' || type() === 'decrease') {
            <label class="ui-field">Stock
              <select name="bucket" [ngModel]="bucket()" (ngModelChange)="bucket.set($event)">
                <option value="on_hand">Sellable</option><option value="damaged">Damaged</option><option value="defective">Defective</option>
              </select>
            </label>
          }
          @if (type() === 'physical_count') {
            <label class="ui-field">Counted quantity<input type="number" min="0" step="any" name="counted" [ngModel]="counted()" (ngModelChange)="counted.set($event)" /></label>
          } @else {
            <label class="ui-field">Quantity<input type="number" min="0" step="any" name="quantity" [ngModel]="quantity()" (ngModelChange)="quantity.set($event)" /></label>
          }
          @if (type() === 'increase') {
            <label class="ui-field">Cost per unit (₹, optional)<input type="number" min="0" step="any" name="unitCost" [(ngModel)]="unitCost" /></label>
          }
          <label class="ui-field">Reason<input name="reason" [(ngModel)]="reason" maxlength="200" placeholder="e.g. Monthly count, expired, water damage" /></label>
          <label class="ui-field">Remarks<input name="remarks" [(ngModel)]="remarks" maxlength="1000" /></label>
        </div>
        <p class="ui-muted">{{ hint() }}</p>
        @if (current() !== null) {
          <p role="status">
            {{ bucketName(effectiveBucket()) }} now: <strong>{{ qty(current()!) }}</strong>
            @if (change() !== null) { · change <strong>{{ sign(change()!) }}</strong> → <strong>{{ qty(current()! + change()!) }}</strong> }
            @if (approvalNeeded()) { · <span class="ui-badge ui-badge-gold">Needs approval</span> }
          </p>
        }
        @if (formError()) { <p class="ui-alert" role="alert">{{ formError() }}</p> }
        @if (formMessage()) { <p class="ui-success" role="status">{{ formMessage() }}</p> }
        <div class="ui-actions"><button class="ui-btn" type="submit" [disabled]="saving()">{{ saving() ? 'Saving…' : 'Save adjustment' }}</button></div>
      </form>
    }

    <section class="ui-card" aria-labelledby="adjust-list-title">
      <header class="ui-toolbar">
        <h2 id="adjust-list-title">Adjustments</h2>
        <label class="ui-field">Status
          <select [ngModel]="criteria().status ?? ''" (ngModelChange)="filter($event)">
            <option value="">All</option>
            <option value="pending_approval">Pending approval</option>
            <option value="applied">Applied</option>
            <option value="rejected">Rejected</option>
            <option value="cancelled">Cancelled</option>
          </select>
        </label>
      </header>
      @if (pending(); as p) {
        <form class="ui-card inventory-decision" (ngSubmit)="confirmDecision()" aria-labelledby="decision-title">
          <h3 id="decision-title">{{ decisionTitle() }} {{ p.adjustment.adjustmentNumber }}</h3>
          <p class="ui-muted">{{ typeLabel(p.adjustment.adjustmentType) }} of {{ p.adjustment.skuCode }} in {{ p.adjustment.warehouseName }} · {{ p.adjustment.reason }}</p>
          <label class="ui-field">{{ p.decision === 'reject' ? 'Reason for rejecting (required)' : 'Remarks (optional)' }}
            <textarea name="decisionRemarks" [(ngModel)]="decisionRemarks" maxlength="1000" rows="2"></textarea></label>
          <div class="ui-actions">
            <button class="ui-btn" type="submit" [disabled]="busy()">{{ decisionTitle() }}</button>
            <button class="ui-btn ui-btn-secondary" type="button" (click)="pending.set(null)">Back</button>
          </div>
        </form>
      }
      @if (actionError()) { <p class="ui-alert" role="alert">{{ actionError() }}</p> }
      @if (failed()) {
        <p class="ui-alert" role="alert">Adjustments could not be loaded. <button class="ui-btn ui-btn-secondary" type="button" (click)="refresh()">Retry</button></p>
      } @else if (page(); as result) {
        @if (result.items.length) {
          <table class="ui-table ui-table-stack" [attr.aria-busy]="loading()">
            <thead><tr><th>No.</th><th>Requested</th><th>SKU</th><th>Warehouse</th><th>Adjustment</th><th class="ui-num">Change</th><th>Reason</th><th>Status</th><th></th></tr></thead>
            <tbody>
              @for (a of result.items; track a.inventoryAdjustmentId) {
                <tr>
                  <td>{{ a.adjustmentNumber }}</td>
                  <td data-label="Requested">{{ a.requestedAt | date: 'medium' }}<br /><span class="ui-muted">{{ a.requestedByName }}</span></td>
                  <td data-label="SKU">{{ a.skuCode }} <span class="ui-muted">{{ a.productName }}</span></td>
                  <td data-label="Warehouse">{{ a.warehouseName }}</td>
                  <td data-label="Adjustment">{{ typeLabel(a.adjustmentType) }} · {{ bucketName(a.stockBucket) }}
                    @if (a.countedQuantity !== null) { <br /><span class="ui-muted">counted {{ qty(a.countedQuantity) }}, system {{ qty(a.systemQuantity) }}</span> }</td>
                  <td data-label="Change" class="ui-num">{{ a.appliedQuantityChange !== null ? sign(a.appliedQuantityChange) : (a.quantity !== null ? '(' + qty(a.quantity) + ')' : '—') }}</td>
                  <td data-label="Reason">{{ a.reason }}@if (a.decisionRemarks) { <br /><span class="ui-muted">{{ a.decidedByName }}: {{ a.decisionRemarks }}</span> }</td>
                  <td data-label="Status"><span [class]="badge(a.status)">{{ status(a.status) }}</span></td>
                  <td>
                    @if (a.status === 'pending_approval') {
                      <div class="ui-actions">
                        @if (can(permissions.approve)) {
                          <button class="ui-btn" type="button" [disabled]="busy()" (click)="decide(a, 'approve')">Approve</button>
                          <button class="ui-btn ui-btn-secondary" type="button" [disabled]="busy()" (click)="decide(a, 'reject')">Reject</button>
                        }
                        @if (can(permissions.adjust)) {
                          <button class="ui-btn ui-btn-secondary" type="button" [disabled]="busy()" (click)="decide(a, 'cancel')">Cancel</button>
                        }
                      </div>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
          <div class="ui-pager">
            <span>{{ result.totalCount }} adjustment{{ result.totalCount === 1 ? '' : 's' }} · page {{ result.page }} of {{ result.totalPages || 1 }}</span>
            <div class="ui-actions">
              <button class="ui-btn ui-btn-secondary" type="button" [disabled]="result.page <= 1" (click)="setPage(result.page - 1)">Previous</button>
              <button class="ui-btn ui-btn-secondary" type="button" [disabled]="result.page >= result.totalPages" (click)="setPage(result.page + 1)">Next</button>
            </div>
          </div>
        } @else {
          <div class="ui-empty"><strong>No adjustments.</strong>Adjustments you record appear here with their approval status.</div>
        }
      } @else {
        <p class="ui-muted" aria-live="polite">Loading adjustments…</p>
      }
    </section>
  `,
})
export class StockAdjustmentsComponent {
  private readonly service = inject(InventoryService);
  private readonly auth = inject(AuthenticationService);

  protected readonly permissions = InventoryPermissions;
  protected readonly can = (code: string) => this.auth.hasPermission(code);
  protected readonly types = ADJUSTMENT_TYPES;
  protected readonly typeLabel = adjustmentTypeLabel;
  protected readonly bucketName = bucketLabel;
  protected readonly status = statusLabel;
  protected readonly badge = statusBadge;
  protected readonly qty = formatQuantity;
  protected readonly sign = signed;

  // form
  protected readonly warehouses = signal<Warehouse[]>([]);
  protected readonly warehouseId = signal('');
  protected readonly sku = signal<SkuChoice | null>(null);
  protected readonly type = signal<AdjustmentType>('physical_count');
  protected readonly bucket = signal<Bucket>('on_hand');
  protected readonly quantity = signal<number | null>(null);
  protected readonly counted = signal<number | null>(null);
  protected readonly requireApproval = signal(true);
  private readonly stockByBucket = signal<Record<Bucket, number> | null>(null);
  protected unitCost: number | null = null;
  protected reason = '';
  protected remarks = '';

  /** Marking damaged/defective and supplier returns take from sellable stock. */
  protected readonly effectiveBucket = computed<Bucket>(() =>
    ['physical_count', 'increase', 'decrease'].includes(this.type()) ? this.bucket() : 'on_hand');
  protected readonly current = computed(() => this.stockByBucket()?.[this.effectiveBucket()] ?? null);
  protected readonly change = computed(() =>
    this.current() === null ? null : adjustmentChange(this.type(), this.current()!, this.quantity(), this.counted()));
  protected readonly approvalNeeded = computed(() => needsApproval(this.requireApproval(), this.change(), this.type()));
  protected readonly hint = computed(() => ADJUSTMENT_TYPES.find((t) => t.value === this.type())?.hint ?? '');
  protected readonly saving = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly formMessage = signal<string | null>(null);

  // list
  private readonly initialStatus = inject(ActivatedRoute).snapshot.queryParamMap.get('status') ?? undefined;
  protected readonly criteria = signal<DocumentSearch>({ status: this.initialStatus, page: 1, pageSize: 25 });
  private readonly refreshCount = signal(0);
  private readonly state = toSignal(
    toObservable(computed(() => ({ criteria: this.criteria(), refresh: this.refreshCount() }))).pipe(
      switchMap(({ criteria }) =>
        this.service.adjustments(criteria).pipe(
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
  protected readonly busy = signal(false);
  protected readonly actionError = signal<string | null>(null);
  protected readonly pending = signal<{ adjustment: StockAdjustment; decision: Decision } | null>(null);
  protected readonly decisionTitle = computed(() =>
    ({ approve: 'Approve', reject: 'Reject', cancel: 'Cancel' } as const)[this.pending()?.decision ?? 'approve']);
  protected decisionRemarks = '';

  constructor() {
    this.service.warehouses().subscribe({
      next: (list) => {
        this.warehouses.set(list);
        this.warehouseId.set((list.find((w) => w.isDefault) ?? list[0])?.warehouseId ?? '');
      },
      error: () => this.warehouses.set([]),
    });
    this.service.settings().subscribe({ next: (s) => this.requireApproval.set(s.requireAdjustmentApproval), error: () => undefined });
  }

  protected loadCurrent(): void {
    this.stockByBucket.set(null);
    const sku = this.sku();
    if (!sku || !this.warehouseId()) return;
    this.service.skuStock(sku.productSkuId).subscribe({
      next: (stock) => {
        const row = stock.warehouses.find((w) => w.warehouseId === this.warehouseId());
        this.stockByBucket.set({
          on_hand: row?.onHandQuantity ?? 0,
          damaged: row?.damagedQuantity ?? 0,
          defective: row?.defectiveQuantity ?? 0,
        });
      },
      error: () => this.stockByBucket.set({ on_hand: 0, damaged: 0, defective: 0 }),
    });
  }

  protected save(): void {
    this.formError.set(null);
    this.formMessage.set(null);
    const sku = this.sku();
    if (!this.warehouseId() || !sku) return this.formError.set('Choose a warehouse and a SKU.');
    if (!this.reason.trim()) return this.formError.set('Enter a reason for the adjustment.');
    const type = this.type();
    if (type === 'physical_count' ? this.counted() === null || this.counted()! < 0 : adjustmentChange(type, 0, this.quantity(), null) === null)
      return this.formError.set(type === 'physical_count' ? 'Enter the counted quantity (zero or more).' : 'Enter a positive quantity with at most 4 decimal places.');

    this.saving.set(true);
    this.service.createAdjustment({
      warehouseId: this.warehouseId(),
      productSkuId: sku.productSkuId,
      adjustmentType: type,
      stockBucket: ['physical_count', 'increase', 'decrease'].includes(type) ? this.bucket() : null,
      quantity: type === 'physical_count' ? null : this.quantity(),
      countedQuantity: type === 'physical_count' ? this.counted() : null,
      unitCost: type === 'increase' ? this.unitCost : null,
      reason: this.reason.trim(),
      remarks: this.remarks.trim() || null,
    }).subscribe({
      next: (created) => {
        this.saving.set(false);
        this.formMessage.set(created.status === 'pending_approval'
          ? `${created.adjustmentNumber} is waiting for approval; stock is unchanged until it is approved.`
          : `${created.adjustmentNumber} applied: ${signed(created.appliedQuantityChange ?? 0)}.`);
        this.quantity.set(null);
        this.counted.set(null);
        this.reason = '';
        this.remarks = '';
        this.loadCurrent();
        this.refresh();
      },
      error: (error: unknown) => {
        this.saving.set(false);
        this.formError.set(apiErrorMessage(error, 'The adjustment could not be saved.'));
      },
    });
  }

  protected decide(adjustment: StockAdjustment, decision: Decision): void {
    this.actionError.set(null);
    this.decisionRemarks = '';
    this.pending.set({ adjustment, decision });
  }

  protected confirmDecision(): void {
    const pending = this.pending();
    if (!pending) return;
    const { adjustment, decision } = pending;
    const remarks = this.decisionRemarks;
    if (decision === 'reject' && !remarks.trim()) {
      this.actionError.set('A rejection reason is required.');
      return;
    }
    this.busy.set(true);
    this.actionError.set(null);
    this.service.decideAdjustment(adjustment.inventoryAdjustmentId, decision, remarks.trim() || null).subscribe({
      next: () => {
        this.busy.set(false);
        this.pending.set(null);
        this.refresh();
        this.loadCurrent();
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.actionError.set(apiErrorMessage(error, 'The decision could not be saved.'));
      },
    });
  }

  protected filter(status: string): void {
    this.criteria.set({ status: status || undefined, page: 1, pageSize: 25 });
  }

  protected setPage(page: number): void {
    this.criteria.update((value) => ({ ...value, page }));
  }

  protected refresh(): void {
    this.refreshCount.update((value) => value + 1);
  }
}
