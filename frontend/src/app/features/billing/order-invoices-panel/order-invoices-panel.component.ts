import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, input } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { catchError, map, of, startWith, switchMap } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { BillingPermissions, InvoiceableOrder, paymentStatusBadge, paymentStatusLabel } from '../billing.models';
import { InvoiceService } from '../invoice.service';

type PanelState = { status: 'loading' } | { status: 'error' } | { status: 'ready'; preview: InvoiceableOrder };

/** The invoices of one order, and the way to issue the next one. Shown on order and bulk-order detail pages. */
@Component({
  selector: 'app-order-invoices-panel',
  imports: [DatePipe, DecimalPipe, RouterLink],
  template: `
    @if (canView()) {
      <section class="ui-card" aria-labelledby="order-invoices-heading">
        <h2 id="order-invoices-heading">Invoices</h2>
        @switch (state().status) {
          @case ('loading') { <p class="ui-muted">Loading invoices…</p> }
          @case ('error') { <p class="ui-muted">Invoices could not be loaded.</p> }
        }
        @if (preview(); as current) {
          @if (current.invoices.length) {
            <table class="ui-table ui-table-stack">
              <thead><tr><th>Invoice</th><th>Date</th><th>Status</th><th class="ui-num">Total</th><th class="ui-num">Paid</th><th class="ui-num">Outstanding</th></tr></thead>
              <tbody>
                @for (invoice of current.invoices; track invoice.invoiceId) {
                  <tr>
                    <td><a [routerLink]="['/invoices', invoice.invoiceId]">{{ invoice.invoiceNumber }}</a></td>
                    <td data-label="Date">{{ invoice.invoiceDate | date: 'mediumDate' }}</td>
                    <td data-label="Status"><span [class]="statusBadge(invoice.paymentStatus)">{{ statusLabel(invoice.paymentStatus) }}</span></td>
                    <td data-label="Total" class="ui-num">{{ invoice.grandTotal | number: '1.2-2' }}</td>
                    <td data-label="Paid" class="ui-num">{{ invoice.amountPaid | number: '1.2-2' }}</td>
                    <td data-label="Outstanding" class="ui-num">{{ invoice.outstandingAmount | number: '1.2-2' }}</td>
                  </tr>
                }
              </tbody>
            </table>
          } @else {
            <p class="ui-muted">No invoices yet.</p>
          }
          @if (current.canInvoice && canCreate()) {
            <div class="ui-actions">
              <a class="ui-btn" [routerLink]="['/invoices/generate', current.orderId]">
                {{ current.isBulkOrder ? 'Invoice fulfilled quantities' : 'Generate invoice' }} · ₹{{ current.total | number: '1.2-2' }}
              </a>
            </div>
          } @else if (!current.canInvoice && current.blockedCode !== 'order_already_invoiced') {
            <p class="ui-muted">{{ current.blockedReason }}</p>
          }
        }
      </section>
    }
  `,
})
export class OrderInvoicesPanelComponent {
  private readonly service = inject(InvoiceService);
  private readonly auth = inject(AuthenticationService);

  readonly orderId = input.required<string>();
  /** Changes when the order changes (e.g. after a fulfillment is recorded) so the panel reloads. */
  readonly version = input<unknown>(null);

  protected readonly statusLabel = paymentStatusLabel;
  protected readonly statusBadge = paymentStatusBadge;
  protected readonly canView = computed(() => this.auth.hasPermission(BillingPermissions.invoicesView));
  protected readonly canCreate = computed(() => this.auth.hasPermission(BillingPermissions.invoicesCreate));

  protected readonly state = toSignal(
    toObservable(computed(() => ({ orderId: this.orderId(), version: this.version(), canView: this.canView() }))).pipe(
      switchMap(({ orderId, canView }) =>
        !canView
          ? of<PanelState>({ status: 'error' })
          : this.service.invoiceable(orderId).pipe(
              map((preview): PanelState => ({ status: 'ready', preview })),
              catchError(() => of<PanelState>({ status: 'error' })),
              startWith<PanelState>({ status: 'loading' }),
            ),
      ),
    ),
    { initialValue: { status: 'loading' } as PanelState },
  );
  protected readonly preview = computed(() => {
    const state = this.state();
    return state.status === 'ready' ? state.preview : null;
  });
}
