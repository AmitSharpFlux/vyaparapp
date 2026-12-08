import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { catchError, map, of, startWith, switchMap } from 'rxjs';
import { CustomerBalancePage } from '../../billing/billing.models';
import { PaymentService } from '../payment.service';

type LoadState = { status: 'loading' } | { status: 'error' } | { status: 'ready'; page: CustomerBalancePage };

/** Receivables by customer: outstanding, overdue and advance balance, highest outstanding first. */
@Component({
  selector: 'app-customer-balances',
  imports: [DatePipe, DecimalPipe, ReactiveFormsModule, RouterLink],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">Receivables</p>
        <h1>Customer balances</h1>
        <p>What each customer owes, what is overdue and any advance they have paid.</p>
      </div>
      <div class="ui-actions"><a class="ui-btn ui-btn-secondary" routerLink="/payments/outstanding">Outstanding invoices</a></div>
    </header>
    <section class="ui-card">
      <form [formGroup]="form" (ngSubmit)="applyFilters()" class="ui-toolbar">
        <label class="ui-field">Customer<input formControlName="customer" placeholder="Name, code or mobile" /></label>
        <label class="ui-check"><input type="checkbox" formControlName="outstandingOnly" /> Only customers with a balance</label>
        <button class="ui-btn ui-btn-secondary" type="submit">Apply filters</button>
      </form>
      @if (failed()) {
        <p class="ui-alert" role="alert">Balances could not be loaded.</p>
      } @else if (page(); as result) {
        @if (result.items.length) {
          <table class="ui-table ui-table-stack" [attr.aria-busy]="loading()">
            <thead><tr><th>Customer</th><th class="ui-num">Open invoices</th><th class="ui-num">Invoiced</th><th class="ui-num">Paid</th><th class="ui-num">Outstanding</th><th class="ui-num">Overdue</th><th class="ui-num">Advance</th><th class="ui-num">Return credit</th><th>Oldest due</th></tr></thead>
            <tbody>
              @for (row of result.items; track row.customerId) {
                <tr>
                  <td><a [routerLink]="['/payments/customers', row.customerId]">{{ row.customerName }}</a><div class="ui-muted">{{ row.customerCode }} · {{ row.mobileNumber }}</div></td>
                  <td data-label="Open invoices" class="ui-num">{{ row.openInvoiceCount }}</td>
                  <td data-label="Invoiced" class="ui-num">{{ row.totalInvoiced | number: '1.2-2' }}</td>
                  <td data-label="Paid" class="ui-num">{{ row.totalPaid | number: '1.2-2' }}</td>
                  <td data-label="Outstanding" class="ui-num"><strong>{{ row.outstanding | number: '1.2-2' }}</strong></td>
                  <td data-label="Overdue" class="ui-num">{{ row.overdueAmount | number: '1.2-2' }}</td>
                  <td data-label="Advance" class="ui-num">{{ row.advanceBalance | number: '1.2-2' }}</td>
                  <td data-label="Return credit" class="ui-num">{{ row.creditBalance | number: '1.2-2' }}</td>
                  <td data-label="Oldest due">{{ row.oldestDueDate ? (row.oldestDueDate | date: 'mediumDate') : '—' }}</td>
                </tr>
              }
            </tbody>
          </table>
          <div class="ui-pager">
            <span>{{ result.totalCount }} customer{{ result.totalCount === 1 ? '' : 's' }} · page {{ result.page }} of {{ result.totalPages }}</span>
            <div class="ui-actions">
              <button class="ui-btn ui-btn-secondary" type="button" [disabled]="result.page <= 1 || loading()" (click)="setPage(result.page - 1)">Previous</button>
              <button class="ui-btn ui-btn-secondary" type="button" [disabled]="result.page >= result.totalPages || loading()" (click)="setPage(result.page + 1)">Next</button>
            </div>
          </div>
        } @else {
          <div class="ui-empty"><strong>No customer balances.</strong>Nothing is owed right now.</div>
        }
      } @else {
        <p class="ui-muted" aria-live="polite">Loading balances…</p>
      }
    </section>
  `,
})
export class CustomerBalancesComponent {
  private readonly service = inject(PaymentService);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly form = this.fb.group({ customer: '', outstandingOnly: true });
  protected readonly criteria = signal({ customer: undefined as string | undefined, outstandingOnly: true, page: 1, pageSize: 25 });
  private readonly state = toSignal(
    toObservable(this.criteria).pipe(
      switchMap((criteria) =>
        this.service.customerBalances(criteria).pipe(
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

  protected applyFilters(): void {
    const value = this.form.getRawValue();
    this.criteria.set({ customer: value.customer.trim() || undefined, outstandingOnly: value.outstandingOnly, page: 1, pageSize: 25 });
  }

  protected setPage(page: number): void {
    this.criteria.update((value) => ({ ...value, page }));
  }
}
