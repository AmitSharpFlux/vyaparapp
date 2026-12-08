import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { apiErrorMessage } from '../../billing/billing.models';
import { conditionLabel, GstTreatment, reasonLabel, SalesReturn } from '../returns.models';
import { ReturnsService } from '../returns.service';

/**
 * Approval screen for users with returns.approve: the request next to the original invoice, the GST treatment for
 * the credit note, and approve or reject (a rejection reason is mandatory). Decisions are recorded with user and time.
 */
@Component({
  selector: 'app-return-approval',
  imports: [DatePipe, DecimalPipe, FormsModule, RouterLink],
  template: `
    @if (current(); as r) {
      <header class="ui-page-heading">
        <div>
          <p class="ui-eyebrow">Approve return</p>
          <h1>{{ r.returnNumber }}</h1>
          <p>Requested by {{ r.createdByName ?? 'staff' }} on {{ r.createdAt | date: 'medium' }} · {{ reason(r.reasonCode) }}</p>
        </div>
        <div class="ui-actions"><a class="ui-btn ui-btn-secondary" [routerLink]="['/returns', r.salesReturnId]">Back to return</a></div>
      </header>
      @if (error()) { <p class="ui-alert" role="alert">{{ error() }}</p> }
      @if (r.status !== 'pending_approval') {
        <p class="ui-alert" role="status">This return is not waiting for approval.</p>
      }
      <section class="ui-card">
        <dl class="ui-figures">
          <div><dt>Customer</dt><dd>{{ r.customerName }}</dd></div>
          <div><dt>Invoice</dt><dd><a [routerLink]="['/invoices', r.invoiceId]">{{ r.invoiceNumber }}</a></dd></div>
          <div><dt>Invoice total</dt><dd>₹{{ r.invoiceGrandTotal | number: '1.2-2' }}</dd></div>
          <div><dt>Paid</dt><dd>₹{{ r.invoiceAmountPaid | number: '1.2-2' }}</dd></div>
          <div class="ui-figure-due"><dt>Return value</dt><dd>₹{{ r.totalAmount | number: '1.2-2' }}</dd></div>
        </dl>
        <table class="ui-table ui-table-stack">
          <thead><tr><th>Item</th><th class="ui-num">Invoiced</th><th class="ui-num">Returned</th><th>Reported condition</th><th class="ui-num">Taxable</th><th class="ui-num">GST</th><th class="ui-num">Total</th></tr></thead>
          <tbody>
            @for (item of r.items; track item.salesReturnItemId) {
              <tr>
                <td>{{ item.productName }} <div class="ui-muted">{{ item.skuCode }}</div></td>
                <td data-label="Invoiced" class="ui-num">{{ item.invoicedQuantity }}</td>
                <td data-label="Returned" class="ui-num">{{ item.quantity }}</td>
                <td data-label="Reported condition">{{ condition(item.reportedCondition) }}</td>
                <td data-label="Taxable" class="ui-num">{{ item.taxableAmount | number: '1.2-2' }}</td>
                <td data-label="GST" class="ui-num">{{ item.taxAmount | number: '1.2-2' }}</td>
                <td data-label="Total" class="ui-num">{{ item.totalAmount | number: '1.2-2' }}</td>
              </tr>
            }
          </tbody>
        </table>
        @if (r.remarks) { <p><strong>Remarks:</strong> {{ r.remarks }}</p> }
        <p class="ui-muted">{{ r.attachments.length }} attachment{{ r.attachments.length === 1 ? '' : 's' }} — open the return to view them.</p>
      </section>

      @if (r.status === 'pending_approval') {
        <section class="ui-card">
          <h2>Decision</h2>
          <div class="ui-form-grid">
            <fieldset class="ui-span-all">
              <legend>GST on the credit note</legend>
              <label class="ui-check"><input type="radio" name="gst" value="reverse_gst" [(ngModel)]="gstTreatment" /> Reverse GST at the invoice's rates (standard)</label>
              <label class="ui-check"><input type="radio" name="gst" value="value_only" [(ngModel)]="gstTreatment" /> Value only — credit the amount without reducing GST</label>
            </fieldset>
            <label class="ui-field ui-span-all">Approval remark<input name="remark" maxlength="1000" [(ngModel)]="remark" /></label>
            <label class="ui-field ui-span-all">Rejection reason (required to reject)<input name="rejection" maxlength="1000" [(ngModel)]="rejectionReason" /></label>
          </div>
          <div class="ui-actions">
            <button class="ui-btn" type="button" [disabled]="busy()" (click)="approve(r)">Approve</button>
            <button class="ui-btn ui-btn-danger" type="button" [disabled]="busy() || !rejectionReason.trim()" (click)="reject(r)">Reject</button>
          </div>
        </section>
      }
    } @else if (error()) {
      <p class="ui-alert" role="alert">{{ error() }}</p>
    } @else {
      <p class="ui-muted" aria-live="polite">Loading return…</p>
    }
  `,
})
export class ReturnApprovalComponent {
  private readonly service = inject(ReturnsService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  private readonly salesReturnId = inject(ActivatedRoute).snapshot.paramMap.get('salesReturnId') ?? '';

  protected readonly reason = reasonLabel;
  protected readonly condition = conditionLabel;
  protected readonly current = signal<SalesReturn | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected gstTreatment: GstTreatment = 'reverse_gst';
  protected remark = '';
  protected rejectionReason = '';

  constructor() {
    this.service.get(this.salesReturnId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (value) => this.current.set(value),
      error: (error: unknown) => this.error.set(apiErrorMessage(error, 'The return could not be loaded.')),
    });
  }

  protected approve(r: SalesReturn): void {
    this.decide(this.service.approve(r.salesReturnId, this.remark.trim() || null, this.gstTreatment));
  }

  protected reject(r: SalesReturn): void {
    if (!this.rejectionReason.trim()) return;
    this.decide(this.service.reject(r.salesReturnId, this.rejectionReason.trim()));
  }

  private decide(request: Observable<SalesReturn>): void {
    this.busy.set(true);
    this.error.set(null);
    request.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (value) => {
        this.busy.set(false);
        void this.router.navigate(['/returns', value.salesReturnId]);
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.error.set(apiErrorMessage(error, 'The decision could not be saved.'));
      },
    });
  }
}
