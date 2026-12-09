import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { catchError, map, of, startWith, switchMap } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { apiErrorMessage } from '../../billing/billing.models';
import {
  DocumentSearch,
  formatQuantity,
  InventoryPermissions,
  lineErrors,
  PagedResult,
  SkuChoice,
  statusBadge,
  statusLabel,
  today,
  Warehouse,
  WarehouseTransfer,
} from '../inventory.models';
import { InventoryService } from '../inventory.service';
import { InventoryNavComponent } from '../shared/inventory-nav.component';
import { SkuPickerComponent } from '../shared/sku-picker.component';

type LoadState = { status: 'loading' } | { status: 'error' } | { status: 'ready'; page: PagedResult<WarehouseTransfer> };

interface TransferLine {
  key: number;
  sku: SkuChoice | null;
  quantity: number | null;
}

@Component({
  selector: 'app-warehouse-transfers',
  imports: [DatePipe, FormsModule, InventoryNavComponent, SkuPickerComponent],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">Inventory</p>
        <h1>Warehouse transfers</h1>
        <p>Move sellable stock between warehouses. Stock leaves the source and arrives at the destination together, or not at all.</p>
      </div>
    </header>
    <app-inventory-nav />

    @if (can(permissions.transfer)) {
      <form class="ui-card" (ngSubmit)="save()" aria-labelledby="transfer-title">
        <h2 id="transfer-title">New transfer</h2>
        @if (warehouses().length < 2) {
          <p class="ui-muted">Add a second active warehouse to transfer stock.</p>
        }
        <div class="ui-form-grid">
          <label class="ui-field">From
            <select name="source" [(ngModel)]="sourceWarehouseId">
              @for (w of warehouses(); track w.warehouseId) { <option [value]="w.warehouseId">{{ w.warehouseName }}</option> }
            </select>
          </label>
          <label class="ui-field">To
            <select name="destination" [(ngModel)]="destinationWarehouseId">
              @for (w of warehouses(); track w.warehouseId) { <option [value]="w.warehouseId">{{ w.warehouseName }}</option> }
            </select>
          </label>
          <label class="ui-field">Date<input type="date" name="transferDate" [(ngModel)]="transferDate" [max]="maxDate" /></label>
          <label class="ui-check"><input type="checkbox" name="completeNow" [(ngModel)]="completeNow" /> Move the stock now</label>
        </div>
        <table class="ui-table">
          <thead><tr><th>SKU</th><th class="ui-num">Quantity</th><th></th></tr></thead>
          <tbody>
            @for (line of lines(); track line.key; let i = $index) {
              <tr>
                <td><app-sku-picker [label]="'SKU for line ' + (i + 1)" [selected]="line.sku" (picked)="update(i, { sku: $event })" /></td>
                <td class="ui-num"><input type="number" min="0" step="any" [name]="'qty' + line.key" [ngModel]="line.quantity"
                  (ngModelChange)="update(i, { quantity: $event })" [attr.aria-label]="'Quantity for line ' + (i + 1)" /></td>
                <td><button class="ui-btn ui-btn-secondary" type="button" (click)="remove(i)" [disabled]="lines().length === 1"
                  [attr.aria-label]="'Remove line ' + (i + 1)">Remove</button></td>
              </tr>
            }
          </tbody>
        </table>
        <button class="ui-btn ui-btn-secondary" type="button" (click)="add()">+ Add line</button>
        <label class="ui-field">Notes<textarea name="notes" [(ngModel)]="notes" maxlength="1000" rows="2"></textarea></label>
        @if (errors().length) { <ul class="ui-alert" role="alert">@for (e of errors(); track e) { <li>{{ e }}</li> }</ul> }
        @if (message()) { <p class="ui-success" role="status">{{ message() }}</p> }
        <div class="ui-actions"><button class="ui-btn" type="submit" [disabled]="saving() || warehouses().length < 2">{{ saving() ? 'Saving…' : 'Save transfer' }}</button></div>
      </form>
    }

    <section class="ui-card" aria-labelledby="transfer-list-title">
      <header class="ui-toolbar">
        <h2 id="transfer-list-title">Transfer history</h2>
        <label class="ui-field">Status
          <select [ngModel]="criteria().status ?? ''" (ngModelChange)="filter($event)">
            <option value="">All</option><option value="pending">Pending</option><option value="completed">Completed</option><option value="cancelled">Cancelled</option>
          </select>
        </label>
      </header>
      @if (cancelling(); as t) {
        <form class="ui-card" (ngSubmit)="confirmCancel()" aria-labelledby="cancel-title">
          <h3 id="cancel-title">Cancel {{ t.transferNumber }}</h3>
          <label class="ui-field">Reason (required)<textarea name="cancelReason" [(ngModel)]="cancelReason" maxlength="500" rows="2"></textarea></label>
          <div class="ui-actions">
            <button class="ui-btn" type="submit" [disabled]="busy()">Cancel transfer</button>
            <button class="ui-btn ui-btn-secondary" type="button" (click)="cancelling.set(null)">Back</button>
          </div>
        </form>
      }
      @if (actionError()) { <p class="ui-alert" role="alert">{{ actionError() }}</p> }
      @if (failed()) {
        <p class="ui-alert" role="alert">Transfers could not be loaded. <button class="ui-btn ui-btn-secondary" type="button" (click)="refresh()">Retry</button></p>
      } @else if (page(); as result) {
        @if (result.items.length) {
          <table class="ui-table ui-table-stack" [attr.aria-busy]="loading()">
            <thead><tr><th>No.</th><th>Date</th><th>From → To</th><th>Items</th><th>Status</th><th>By</th><th></th></tr></thead>
            <tbody>
              @for (t of result.items; track t.warehouseTransferId) {
                <tr>
                  <td>{{ t.transferNumber }}</td>
                  <td data-label="Date">{{ t.transferDate | date: 'mediumDate' }}</td>
                  <td data-label="From → To">{{ t.sourceWarehouseName }} → {{ t.destinationWarehouseName }}</td>
                  <td data-label="Items">
                    @for (item of t.items; track item.warehouseTransferItemId) { <div>{{ item.skuCode }} × {{ qty(item.quantity) }} {{ item.unitName }}</div> }
                    @if (t.notes) { <span class="ui-muted">{{ t.notes }}</span> }
                  </td>
                  <td data-label="Status"><span [class]="badge(t.status)">{{ status(t.status) }}</span>
                    @if (t.cancellationReason) { <br /><span class="ui-muted">{{ t.cancellationReason }}</span> }</td>
                  <td data-label="By">{{ t.createdByName }}@if (t.completedByName) { <br /><span class="ui-muted">completed by {{ t.completedByName }}</span> }</td>
                  <td>
                    @if (t.status === 'pending' && can(permissions.transfer)) {
                      <div class="ui-actions">
                        <button class="ui-btn" type="button" [disabled]="busy()" (click)="complete(t)">Complete</button>
                        <button class="ui-btn ui-btn-secondary" type="button" [disabled]="busy()" (click)="startCancel(t)">Cancel</button>
                      </div>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
          <div class="ui-pager">
            <span>{{ result.totalCount }} transfer{{ result.totalCount === 1 ? '' : 's' }} · page {{ result.page }} of {{ result.totalPages || 1 }}</span>
            <div class="ui-actions">
              <button class="ui-btn ui-btn-secondary" type="button" [disabled]="result.page <= 1" (click)="setPage(result.page - 1)">Previous</button>
              <button class="ui-btn ui-btn-secondary" type="button" [disabled]="result.page >= result.totalPages" (click)="setPage(result.page + 1)">Next</button>
            </div>
          </div>
        } @else {
          <div class="ui-empty"><strong>No transfers yet.</strong></div>
        }
      } @else {
        <p class="ui-muted" aria-live="polite">Loading transfers…</p>
      }
    </section>
  `,
})
export class WarehouseTransfersComponent {
  private readonly service = inject(InventoryService);
  private readonly auth = inject(AuthenticationService);
  private nextKey = 1;

  protected readonly permissions = InventoryPermissions;
  protected readonly can = (code: string) => this.auth.hasPermission(code);
  protected readonly qty = formatQuantity;
  protected readonly status = statusLabel;
  protected readonly badge = statusBadge;
  protected readonly maxDate = today();

  protected readonly warehouses = signal<Warehouse[]>([]);
  protected readonly lines = signal<TransferLine[]>([this.blank()]);
  protected readonly errors = signal<string[]>([]);
  protected readonly message = signal<string | null>(null);
  protected readonly saving = signal(false);
  protected sourceWarehouseId = '';
  protected destinationWarehouseId = '';
  protected transferDate = today();
  protected completeNow = true;
  protected notes = '';

  private readonly initialStatus = inject(ActivatedRoute).snapshot.queryParamMap.get('status') ?? undefined;
  protected readonly criteria = signal<DocumentSearch>({ status: this.initialStatus, page: 1, pageSize: 25 });
  private readonly refreshCount = signal(0);
  private readonly state = toSignal(
    toObservable(computed(() => ({ criteria: this.criteria(), refresh: this.refreshCount() }))).pipe(
      switchMap(({ criteria }) =>
        this.service.transfers(criteria).pipe(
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
  protected readonly cancelling = signal<WarehouseTransfer | null>(null);
  protected cancelReason = '';

  constructor() {
    this.service.warehouses().subscribe({
      next: (list) => {
        this.warehouses.set(list);
        const source = list.find((w) => w.isDefault) ?? list[0];
        this.sourceWarehouseId = source?.warehouseId ?? '';
        this.destinationWarehouseId = list.find((w) => w.warehouseId !== this.sourceWarehouseId)?.warehouseId ?? '';
      },
      error: () => this.warehouses.set([]),
    });
  }

  protected add(): void {
    this.lines.update((lines) => [...lines, this.blank()]);
  }

  protected remove(index: number): void {
    this.lines.update((lines) => lines.filter((_, i) => i !== index));
  }

  protected update(index: number, patch: Partial<TransferLine>): void {
    this.lines.update((lines) => lines.map((line, i) => (i === index ? { ...line, ...patch } : line)));
  }

  protected save(): void {
    this.message.set(null);
    const lines = this.lines();
    const errors = lineErrors(lines.map((l) => ({ productSkuId: l.sku?.productSkuId ?? null, quantity: l.quantity })));
    if (!this.sourceWarehouseId || !this.destinationWarehouseId) errors.unshift('Choose both warehouses.');
    else if (this.sourceWarehouseId === this.destinationWarehouseId) errors.unshift('Choose two different warehouses.');
    this.errors.set(errors);
    if (errors.length) return;

    this.saving.set(true);
    this.service.createTransfer({
      sourceWarehouseId: this.sourceWarehouseId,
      destinationWarehouseId: this.destinationWarehouseId,
      transferDate: this.transferDate || null,
      notes: this.notes.trim() || null,
      completeNow: this.completeNow,
      items: lines.map((l) => ({ productSkuId: l.sku!.productSkuId, quantity: l.quantity! })),
    }).subscribe({
      next: (transfer) => {
        this.saving.set(false);
        this.message.set(`${transfer.transferNumber} ${transfer.status === 'completed' ? 'completed: stock moved.' : 'saved as pending; no stock has moved yet.'}`);
        this.lines.set([this.blank()]);
        this.notes = '';
        this.refresh();
      },
      error: (error: unknown) => {
        this.saving.set(false);
        this.errors.set([apiErrorMessage(error, 'The transfer could not be saved.')]);
      },
    });
  }

  protected complete(transfer: WarehouseTransfer): void {
    this.run(this.service.completeTransfer(transfer.warehouseTransferId), 'The transfer could not be completed.');
  }

  protected startCancel(transfer: WarehouseTransfer): void {
    this.cancelReason = '';
    this.actionError.set(null);
    this.cancelling.set(transfer);
  }

  protected confirmCancel(): void {
    const transfer = this.cancelling();
    if (!transfer) return;
    if (!this.cancelReason.trim()) {
      this.actionError.set('Enter a reason for cancelling.');
      return;
    }
    this.run(this.service.cancelTransfer(transfer.warehouseTransferId, this.cancelReason.trim()), 'The transfer could not be cancelled.');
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

  private run(request: ReturnType<InventoryService['completeTransfer']>, fallback: string): void {
    this.busy.set(true);
    this.actionError.set(null);
    request.subscribe({
      next: () => {
        this.busy.set(false);
        this.cancelling.set(null);
        this.refresh();
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.actionError.set(apiErrorMessage(error, fallback));
      },
    });
  }

  private blank(): TransferLine {
    return { key: this.nextKey++, sku: null, quantity: null };
  }
}
