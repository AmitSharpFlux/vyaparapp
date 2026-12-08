import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { apiErrorMessage } from '../../billing/billing.models';
import { saveBlob } from '../../billing/pdf-download';
import {
  conditionLabel,
  reasonLabel,
  ReturnAction,
  ReturnPermissions,
  returnStatusBadge,
  returnStatusLabel,
  roundMoney,
  SalesReturn,
  SalesReturnAttachment,
  STOCK_CONDITIONS,
  StockCondition,
} from '../returns.models';
import { ReturnsService } from '../returns.service';

interface DispositionRow {
  salesReturnItemId: string;
  condition: StockCondition;
  quantity: number;
  location: string;
}

/**
 * One return: the original invoice, quantities and amounts, approval history, settlement (credit note, refunds,
 * credit, replacements), stock disposition and attachments. Only the actions the API allows for the user are shown.
 */
@Component({
  selector: 'app-return-detail',
  imports: [DatePipe, DecimalPipe, FormsModule, RouterLink],
  template: `
    @if (loadError()) {
      <p class="ui-alert" role="alert">{{ loadError() }}</p>
    } @else if (current(); as r) {
      <header class="ui-page-heading">
        <div>
          <p class="ui-eyebrow">Sales return</p>
          <h1>{{ r.returnNumber }} <span [class]="badge(r.status)">{{ label(r.status) }}</span></h1>
          <p>{{ r.customerName }} · {{ reason(r.reasonCode) }} · {{ r.returnDate | date: 'mediumDate' }}</p>
        </div>
        <div class="ui-actions">
          <a class="ui-btn ui-btn-secondary" routerLink="/returns">All returns</a>
          @if (allowed('update')) { <a class="ui-btn ui-btn-secondary" [routerLink]="['/returns', r.salesReturnId, 'edit']">Edit</a> }
          @if (allowed('submit')) { <button class="ui-btn" type="button" [disabled]="busy()" (click)="run(service.submit(r.salesReturnId), 'Submitted for approval.')">Submit for approval</button> }
          @if (allowed('approve')) { <a class="ui-btn" [routerLink]="['/returns', r.salesReturnId, 'approval']">Review approval</a> }
          @if (allowed('refund')) { <a class="ui-btn" [routerLink]="['/returns', r.salesReturnId, 'refund']">Refund</a> }
          @if (allowed('replace')) { <a class="ui-btn ui-btn-secondary" [routerLink]="['/returns', r.salesReturnId, 'replacement']">Replacement</a> }
          @if (allowed('issue_credit_note')) { <button class="ui-btn ui-btn-secondary" type="button" [disabled]="busy()" (click)="issueCreditNote(r)">Issue credit note</button> }
          @if (allowed('complete')) { <button class="ui-btn" type="button" [disabled]="busy()" (click)="run(service.complete(r.salesReturnId), 'Return completed.')">Complete return</button> }
        </div>
      </header>

      @if (message()) { <p class="ui-alert ui-alert-success" role="status">{{ message() }}</p> }
      @if (error()) { <p class="ui-alert" role="alert">{{ error() }}</p> }
      @if (r.status === 'rejected') { <p class="ui-alert" role="status">Rejected: {{ r.rejectionReason }}</p> }
      @if (r.status === 'cancelled') { <p class="ui-alert" role="status">Cancelled: {{ r.cancellationReason }}</p> }

      <section class="ui-card">
        <dl class="ui-figures" aria-label="Return amounts">
          <div><dt>Return value</dt><dd>₹{{ r.totalAmount | number: '1.2-2' }}</dd></div>
          <div><dt>GST</dt><dd>₹{{ r.taxAmount | number: '1.2-2' }}</dd></div>
          <div><dt>Settled</dt><dd>₹{{ r.resolvedAmount | number: '1.2-2' }}</dd></div>
          <div class="ui-figure-due"><dt>To settle</dt><dd>₹{{ r.unresolvedAmount | number: '1.2-2' }}</dd></div>
        </dl>
        <dl class="ui-dl">
          <dt>Original invoice</dt>
          <dd><a [routerLink]="['/invoices', r.invoiceId]">{{ r.invoiceNumber }}</a> of {{ r.invoiceDate | date: 'mediumDate' }} · total ₹{{ r.invoiceGrandTotal | number: '1.2-2' }}, paid ₹{{ r.invoiceAmountPaid | number: '1.2-2' }}</dd>
          <dt>Order</dt><dd><a [routerLink]="['/orders', r.orderId]">{{ r.orderNumber }}</a></dd>
          <dt>GST treatment</dt><dd>{{ r.gstTreatment === 'value_only' ? 'Value only (GST not reduced)' : 'Reverse GST at invoice rates' }}</dd>
          @if (r.remarks) { <dt>Remarks</dt><dd>{{ r.remarks }}</dd> }
          @if (r.creditNote; as note) {
            <dt>Credit note</dt>
            <dd><a [routerLink]="['/returns/credit-notes', note.creditNoteId]">{{ note.creditNoteNumber }}</a> · ₹{{ note.totalAmount | number: '1.2-2' }}</dd>
          }
          @if (r.inventoryStatus) { <dt>Stock</dt><dd>{{ inventoryLabel(r.inventoryStatus) }}</dd> }
        </dl>
      </section>

      <section class="ui-card">
        <h2>Returned items</h2>
        <table class="ui-table ui-table-stack">
          <thead><tr><th>Item</th><th class="ui-num">Invoiced</th><th class="ui-num">Returned</th><th>Reported</th><th class="ui-num">Taxable</th><th class="ui-num">GST</th><th class="ui-num">Total</th><th class="ui-num">Inspected</th></tr></thead>
          <tbody>
            @for (item of r.items; track item.salesReturnItemId) {
              <tr>
                <td>{{ item.productName }} <div class="ui-muted">{{ item.skuCode }} · HSN {{ item.hsnSacCode ?? '—' }} · {{ item.gstRate }}%</div></td>
                <td data-label="Invoiced" class="ui-num">{{ item.invoicedQuantity }}</td>
                <td data-label="Returned" class="ui-num">{{ item.quantity }} {{ item.unitName }}</td>
                <td data-label="Reported">{{ condition(item.reportedCondition) }}</td>
                <td data-label="Taxable" class="ui-num">{{ item.taxableAmount | number: '1.2-2' }}</td>
                <td data-label="GST" class="ui-num">{{ item.taxAmount | number: '1.2-2' }}</td>
                <td data-label="Total" class="ui-num">{{ item.totalAmount | number: '1.2-2' }}</td>
                <td data-label="Inspected" class="ui-num">{{ item.disposedQuantity }} / {{ item.quantity }}</td>
              </tr>
            }
          </tbody>
        </table>
      </section>

      @if (allowed('issue_credit')) {
        <section class="ui-card">
          <h2>Issue customer credit</h2>
          <p class="ui-muted">Adds to {{ r.customerName }}'s credit balance, usable on future invoices.</p>
          <form class="ui-toolbar" (ngSubmit)="issueCredit(r)">
            <label class="ui-field">Amount<input type="number" name="creditAmount" min="0.01" step="0.01" [max]="r.unresolvedAmount" [(ngModel)]="creditAmount" /></label>
            <label class="ui-field">Remarks<input name="creditRemarks" maxlength="1000" [(ngModel)]="creditRemarks" /></label>
            <div class="ui-actions"><button class="ui-btn" type="submit" [disabled]="busy() || !validCredit(r)">Issue credit</button></div>
          </form>
        </section>
      }

      @if (allowed('record_disposition')) {
        <section class="ui-card">
          <h2>Stock disposition</h2>
          <p class="ui-muted">Record the inspected condition. Good stock is resellable; damaged, defective and supplier-return stock is kept separately.</p>
          @for (row of dispositionRows(); track $index) {
            <div class="ui-toolbar">
              <label class="ui-field">Item
                <select [name]="'item' + $index" [(ngModel)]="row.salesReturnItemId">
                  @for (item of r.items; track item.salesReturnItemId) { <option [value]="item.salesReturnItemId">{{ item.productName }} ({{ item.quantity - item.disposedQuantity }} left)</option> }
                </select>
              </label>
              <label class="ui-field">Condition
                <select [name]="'condition' + $index" [(ngModel)]="row.condition">
                  @for (option of conditions; track option.value) { <option [value]="option.value">{{ option.label }} — {{ option.hint }}</option> }
                </select>
              </label>
              <label class="ui-field">Quantity<input type="number" [name]="'qty' + $index" min="0" step="any" [(ngModel)]="row.quantity" /></label>
              <label class="ui-field">Location<input [name]="'loc' + $index" maxlength="100" [(ngModel)]="row.location" placeholder="Shelf, bin…" /></label>
            </div>
          }
          <div class="ui-actions">
            <button class="ui-btn ui-btn-secondary" type="button" (click)="addDispositionRow(r)">Add line</button>
            <button class="ui-btn" type="button" [disabled]="busy()" (click)="recordDisposition(r)">Record disposition</button>
          </div>
        </section>
      }

      @if (r.dispositions.length) {
        <section class="ui-card">
          <h2>Inspected stock</h2>
          <table class="ui-table ui-table-stack">
            <thead><tr><th>Item</th><th>Condition</th><th>Bucket</th><th class="ui-num">Qty</th><th>Location</th><th>Recorded</th></tr></thead>
            <tbody>
              @for (d of r.dispositions; track d.salesReturnStockDispositionId) {
                <tr>
                  <td>{{ itemName(r, d.salesReturnItemId) }}</td>
                  <td data-label="Condition">{{ condition(d.condition) }}</td>
                  <td data-label="Bucket"><span [class]="d.restockable ? 'ui-badge' : 'ui-badge ui-badge-muted'">{{ d.stockBucket.replaceAll('_', ' ') }}</span></td>
                  <td data-label="Qty" class="ui-num">{{ d.quantity }}</td>
                  <td data-label="Location">{{ d.location ?? '—' }}</td>
                  <td data-label="Recorded">{{ d.recordedAt | date: 'short' }}</td>
                </tr>
              }
            </tbody>
          </table>
        </section>
      }

      @if (r.resolutions.length) {
        <section class="ui-card">
          <h2>Settlement</h2>
          <table class="ui-table ui-table-stack">
            <thead><tr><th>Method</th><th>Details</th><th class="ui-num">Amount</th><th>When</th></tr></thead>
            <tbody>
              @for (refund of r.refunds; track refund.refundTransactionId) {
                <tr><td>Refund</td><td data-label="Details">{{ refund.refundNumber }} · {{ refund.methodName }}{{ refund.referenceNumber ? ' · ' + refund.referenceNumber : '' }}</td>
                  <td data-label="Amount" class="ui-num">{{ refund.amount | number: '1.2-2' }}</td><td data-label="When">{{ refund.refundDate | date: 'mediumDate' }}</td></tr>
              }
              @for (resolution of credits(r); track resolution.salesReturnResolutionId) {
                <tr><td>Customer credit</td><td data-label="Details"><a [routerLink]="['/returns/customer-credit', r.customerId]">Credit ledger</a>{{ resolution.remarks ? ' · ' + resolution.remarks : '' }}</td>
                  <td data-label="Amount" class="ui-num">{{ resolution.amount | number: '1.2-2' }}</td><td data-label="When">{{ resolution.createdAt | date: 'short' }}</td></tr>
              }
              @for (replacement of r.replacements; track replacement.replacementOrderId) {
                <tr><td>Replacement</td>
                  <td data-label="Details"><a [routerLink]="['/orders', replacement.orderId]">{{ replacement.orderNumber }}</a> worth ₹{{ replacement.replacementValue | number: '1.2-2' }}; customer pays ₹{{ replacement.priceDifference | number: '1.2-2' }}</td>
                  <td data-label="Amount" class="ui-num">{{ replacement.appliedReturnAmount | number: '1.2-2' }}</td><td data-label="When">{{ replacement.createdAt | date: 'short' }}</td></tr>
              }
            </tbody>
          </table>
        </section>
      }

      <section class="ui-card">
        <h2>Attachments</h2>
        @if (r.attachments.length) {
          <ul>
            @for (file of r.attachments; track file.salesReturnAttachmentId) {
              <li><button class="ui-btn ui-btn-secondary" type="button" (click)="download(r, file)">{{ file.fileName }}</button>
                <span class="ui-muted"> {{ (file.sizeBytes / 1024) | number: '1.0-0' }} KB · {{ file.uploadedAt | date: 'short' }}</span></li>
            }
          </ul>
        } @else { <p class="ui-muted">No photos or documents.</p> }
        @if (allowed('upload_attachment')) {
          <label class="ui-field">Add a photo or PDF (up to 5 MB)
            <input type="file" accept="image/png,image/jpeg,image/webp,application/pdf" (change)="upload(r, $event)" [disabled]="busy()" />
          </label>
        }
      </section>

      <section class="ui-card">
        <h2>History</h2>
        <ol class="history">
          @for (entry of r.history; track entry.salesReturnApprovalId) {
            <li><strong>{{ entry.action.replaceAll('_', ' ') }}</strong> by {{ entry.actedByName ?? 'User' }} · {{ entry.actedAt | date: 'medium' }}
              @if (entry.remark) { <div class="ui-muted">{{ entry.remark }}</div> }</li>
          }
        </ol>
      </section>

      @if (allowed('cancel')) {
        <section class="ui-card">
          <h2>Cancel return</h2>
          <form class="ui-toolbar" (ngSubmit)="cancel(r)">
            <label class="ui-field">Reason<input name="cancelReason" maxlength="1000" [(ngModel)]="cancelReason" required /></label>
            <div class="ui-actions"><button class="ui-btn ui-btn-danger" type="submit" [disabled]="busy() || !cancelReason.trim()">Cancel return</button></div>
          </form>
        </section>
      }
    } @else {
      <p class="ui-muted" aria-live="polite">Loading return…</p>
    }
  `,
  styles: `
    .history { margin: 0; padding-left: 1.2rem; display: grid; gap: 0.5rem; }
  `,
})
export class ReturnDetailComponent {
  protected readonly service = inject(ReturnsService);
  private readonly auth = inject(AuthenticationService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly salesReturnId = inject(ActivatedRoute).snapshot.paramMap.get('salesReturnId') ?? '';

  protected readonly label = returnStatusLabel;
  protected readonly badge = returnStatusBadge;
  protected readonly reason = reasonLabel;
  protected readonly condition = conditionLabel;
  protected readonly conditions = STOCK_CONDITIONS;
  protected readonly permissions = ReturnPermissions;

  protected readonly current = signal<SalesReturn | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly message = signal<string | null>(null);
  protected readonly dispositionRows = signal<DispositionRow[]>([]);
  protected readonly allowedActions = computed(() => new Set(this.current()?.allowedActions ?? []));
  protected creditAmount = 0;
  protected creditRemarks = '';
  protected cancelReason = '';

  constructor() {
    this.load();
  }

  protected allowed(action: ReturnAction): boolean {
    return this.allowedActions().has(action);
  }

  protected load(): void {
    this.service.get(this.salesReturnId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (value) => this.show(value),
      error: (error: unknown) => this.loadError.set(apiErrorMessage(error, 'The return could not be loaded.')),
    });
  }

  protected run(request: Observable<SalesReturn>, success: string): void {
    this.busy.set(true);
    this.error.set(null);
    this.message.set(null);
    request.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (value) => {
        this.busy.set(false);
        this.message.set(success);
        this.show(value);
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.error.set(apiErrorMessage(error, 'The action could not be completed.'));
      },
    });
  }

  protected validCredit(r: SalesReturn): boolean {
    const amount = Number(this.creditAmount);
    return amount > 0 && amount <= r.unresolvedAmount && roundMoney(amount) === amount;
  }

  protected issueCredit(r: SalesReturn): void {
    if (!this.validCredit(r)) return;
    this.run(this.service.issueCredit(r.salesReturnId, Number(this.creditAmount), this.creditRemarks.trim() || null), 'Customer credit issued.');
  }

  protected issueCreditNote(r: SalesReturn): void {
    this.busy.set(true);
    this.error.set(null);
    this.service.issueCreditNote(r.salesReturnId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (note) => {
        this.busy.set(false);
        this.message.set(`Credit note ${note.creditNoteNumber} issued.`);
        this.load();
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.error.set(apiErrorMessage(error, 'The credit note could not be issued.'));
      },
    });
  }

  protected addDispositionRow(r: SalesReturn): void {
    const open = r.items.find((item) => item.quantity > item.disposedQuantity) ?? r.items[0];
    this.dispositionRows.update((rows) => [...rows, { salesReturnItemId: open.salesReturnItemId, condition: 'good', quantity: 0, location: '' }]);
  }

  protected recordDisposition(r: SalesReturn): void {
    const items = this.dispositionRows()
      .filter((row) => Number(row.quantity) > 0)
      .map((row) => ({ salesReturnItemId: row.salesReturnItemId, condition: row.condition, quantity: Number(row.quantity), location: row.location.trim() || null }));
    if (items.length === 0) {
      this.error.set('Enter the quantity inspected.');
      return;
    }
    this.run(this.service.recordDisposition(r.salesReturnId, { items }), 'Stock disposition recorded.');
  }

  protected cancel(r: SalesReturn): void {
    if (!this.cancelReason.trim()) return;
    this.run(this.service.cancel(r.salesReturnId, this.cancelReason.trim()), 'Return cancelled.');
  }

  protected upload(r: SalesReturn, event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;
    input.value = '';
    this.run(this.service.uploadAttachment(r.salesReturnId, file), 'Attachment added.');
  }

  protected download(r: SalesReturn, file: SalesReturnAttachment): void {
    this.service.attachment(r.salesReturnId, file.salesReturnAttachmentId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (blob) => saveBlob(blob, file.fileName),
      error: (error: unknown) => this.error.set(apiErrorMessage(error, 'The attachment could not be downloaded.')),
    });
  }

  protected credits(r: SalesReturn) {
    return r.resolutions.filter((x) => x.resolutionType === 'customer_credit');
  }

  protected itemName(r: SalesReturn, itemId: string): string {
    return r.items.find((x) => x.salesReturnItemId === itemId)?.productName ?? '';
  }

  protected inventoryLabel(status: string): string {
    switch (status) {
      case 'not_tracked':
        return 'Inventory is not tracked for this shop';
      case 'pending_inventory_module':
        return 'Recorded; will be applied when the inventory module is enabled';
      default:
        return 'Applied to stock';
    }
  }

  private show(value: SalesReturn): void {
    this.current.set(value);
    this.creditAmount = value.unresolvedAmount;
    const open = value.items.filter((item) => item.quantity > item.disposedQuantity);
    this.dispositionRows.set(
      open.map((item) => ({
        salesReturnItemId: item.salesReturnItemId,
        condition: item.reportedCondition,
        quantity: Math.round((item.quantity - item.disposedQuantity) * 10000) / 10000,
        location: '',
      })),
    );
  }
}
