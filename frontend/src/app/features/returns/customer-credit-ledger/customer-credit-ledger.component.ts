import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { apiErrorMessage, InvoiceListItem } from '../../billing/billing.models';
import { InvoiceService } from '../../billing/invoice.service';
import { CREDIT_TRANSACTION_LABELS, CustomerCredit, ReturnPermissions, roundMoney } from '../returns.models';
import { ReturnsService } from '../returns.service';

/**
 * A customer's credit from returns: balance, full transaction history, and using the credit on an open invoice
 * (recorded as a customer-credit payment, which can be reversed to restore the credit).
 */
@Component({
  selector: 'app-customer-credit-ledger',
  imports: [DatePipe, DecimalPipe, FormsModule, RouterLink],
  template: `
    @if (credit(); as c) {
      <header class="ui-page-heading">
        <div>
          <p class="ui-eyebrow">Customer credit</p>
          <h1>{{ c.customerName }}</h1>
          <p>Credit from sales returns, usable against this customer's invoices.</p>
        </div>
        <div class="ui-actions"><a class="ui-btn ui-btn-secondary" [routerLink]="['/payments/customers', c.customerId]">Payment summary</a></div>
      </header>
      @if (message()) { <p class="ui-alert ui-alert-success" role="status">{{ message() }}</p> }
      @if (error()) { <p class="ui-alert" role="alert">{{ error() }}</p> }
      <section class="ui-card">
        <dl class="ui-figures">
          <div class="ui-figure-due"><dt>Available credit</dt><dd>₹{{ c.balance | number: '1.2-2' }}</dd></div>
          <div><dt>Issued and restored</dt><dd>₹{{ c.totalIssued | number: '1.2-2' }}</dd></div>
          <div><dt>Used</dt><dd>₹{{ c.totalApplied | number: '1.2-2' }}</dd></div>
        </dl>
      </section>

      @if (canApply && c.balance > 0) {
        <section class="ui-card">
          <h2>Use credit on an invoice</h2>
          @if (openInvoices().length) {
            <form class="ui-toolbar" (ngSubmit)="apply(c)">
              <label class="ui-field">Invoice
                <select name="invoice" [(ngModel)]="invoiceId" (ngModelChange)="suggest(c)">
                  <option value="">Select…</option>
                  @for (invoice of openInvoices(); track invoice.invoiceId) {
                    <option [value]="invoice.invoiceId">{{ invoice.invoiceNumber }} — ₹{{ invoice.outstandingAmount | number: '1.2-2' }} due</option>
                  }
                </select>
              </label>
              <label class="ui-field">Amount<input type="number" name="amount" min="0.01" step="0.01" [(ngModel)]="amount" /></label>
              <label class="ui-field">Remarks<input name="remarks" maxlength="1000" [(ngModel)]="remarks" /></label>
              <div class="ui-actions"><button class="ui-btn" type="submit" [disabled]="busy() || !canSubmit(c)">Apply credit</button></div>
            </form>
          } @else {
            <p class="ui-muted">This customer has no open invoices.</p>
          }
        </section>
      }

      <section class="ui-card">
        <h2>Transactions</h2>
        @if (c.entries.length) {
          <table class="ui-table ui-table-stack">
            <thead><tr><th>#</th><th>Date</th><th>Type</th><th>Details</th><th class="ui-num">Amount</th><th class="ui-num">Balance</th></tr></thead>
            <tbody>
              @for (entry of c.entries; track entry.customerCreditTransactionId) {
                <tr>
                  <td>{{ entry.entryNumber }}</td>
                  <td data-label="Date">{{ entry.createdAt | date: 'medium' }}</td>
                  <td data-label="Type">{{ typeLabel(entry.transactionType) }}</td>
                  <td data-label="Details">
                    @if (entry.salesReturnId) { <a [routerLink]="['/returns', entry.salesReturnId]">Return</a> }
                    @if (entry.invoiceId && entry.transactionType !== 'credit_issued') { <a [routerLink]="['/invoices', entry.invoiceId]">Invoice</a> }
                    @if (entry.paymentId) { <a [routerLink]="['/payments', entry.paymentId]">Payment</a> }
                    @if (entry.replacementOrderId) { <span class="ui-badge ui-badge-muted">Replacement</span> }
                    @if (entry.remarks) { <div class="ui-muted">{{ entry.remarks }}</div> }
                  </td>
                  <td data-label="Amount" class="ui-num">{{ entry.amount | number: '1.2-2' }}</td>
                  <td data-label="Balance" class="ui-num"><strong>{{ entry.balanceAfter | number: '1.2-2' }}</strong></td>
                </tr>
              }
            </tbody>
          </table>
          <div class="ui-pager">
            <span>{{ c.totalCount }} entr{{ c.totalCount === 1 ? 'y' : 'ies' }} · page {{ c.page }} of {{ c.totalPages }}</span>
            <div class="ui-actions">
              <button class="ui-btn ui-btn-secondary" type="button" [disabled]="c.page <= 1" (click)="load(c.page - 1)">Newer</button>
              <button class="ui-btn ui-btn-secondary" type="button" [disabled]="c.page >= c.totalPages" (click)="load(c.page + 1)">Older</button>
            </div>
          </div>
        } @else {
          <div class="ui-empty"><strong>No credit yet.</strong>Credit is issued when a return is settled as customer credit or replacement.</div>
        }
      </section>
    } @else if (error()) {
      <p class="ui-alert" role="alert">{{ error() }}</p>
    } @else {
      <p class="ui-muted" aria-live="polite">Loading credit…</p>
    }
  `,
})
export class CustomerCreditLedgerComponent {
  private readonly service = inject(ReturnsService);
  private readonly invoices = inject(InvoiceService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly customerId = inject(ActivatedRoute).snapshot.paramMap.get('customerId') ?? '';
  protected readonly canApply = inject(AuthenticationService).hasPermission(ReturnPermissions.creditApply);

  protected readonly credit = signal<CustomerCredit | null>(null);
  protected readonly openInvoices = signal<InvoiceListItem[]>([]);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly message = signal<string | null>(null);
  protected readonly selectedInvoice = computed(() => this.openInvoices().find((x) => x.invoiceId === this.invoiceId) ?? null);
  protected invoiceId = '';
  protected amount = 0;
  protected remarks = '';

  constructor() {
    this.load(1);
    this.loadInvoices();
  }

  protected load(page: number): void {
    this.service.customerCredit(this.customerId, page).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (value) => this.credit.set(value),
      error: (error: unknown) => this.error.set(apiErrorMessage(error, 'The credit ledger could not be loaded.')),
    });
  }

  protected typeLabel(type: string): string {
    return CREDIT_TRANSACTION_LABELS[type] ?? type;
  }

  /** Suggests the smaller of the credit balance and the invoice's outstanding amount. */
  protected suggest(c: CustomerCredit): void {
    const invoice = this.openInvoices().find((x) => x.invoiceId === this.invoiceId);
    this.amount = invoice ? roundMoney(Math.min(c.balance, invoice.outstandingAmount)) : 0;
  }

  protected canSubmit(c: CustomerCredit): boolean {
    const invoice = this.openInvoices().find((x) => x.invoiceId === this.invoiceId);
    const amount = Number(this.amount);
    return !!invoice && amount > 0 && roundMoney(amount) === amount && amount <= c.balance && amount <= invoice.outstandingAmount;
  }

  protected apply(c: CustomerCredit): void {
    if (!this.canSubmit(c)) return;
    this.busy.set(true);
    this.error.set(null);
    this.service.applyCredit(c.customerId, this.invoiceId, Number(this.amount), this.remarks.trim() || null)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (result) => {
          this.busy.set(false);
          this.message.set(`₹${result.amount.toFixed(2)} applied to ${result.invoiceNumber} (payment ${result.paymentNumber}).`);
          this.invoiceId = '';
          this.amount = 0;
          this.remarks = '';
          this.load(1);
          this.loadInvoices();
        },
        error: (error: unknown) => {
          this.busy.set(false);
          this.error.set(apiErrorMessage(error, 'The credit could not be applied.'));
        },
      });
  }

  private loadInvoices(): void {
    if (!this.canApply) return;
    this.invoices.search({ customerId: this.customerId, page: 1, pageSize: 100 }).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (page) => this.openInvoices.set(page.items.filter((x) => x.status === 'issued' && x.outstandingAmount > 0)),
      error: () => this.openInvoices.set([]),
    });
  }
}
