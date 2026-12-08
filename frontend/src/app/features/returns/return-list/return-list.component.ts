import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { catchError, map, of, startWith, switchMap } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import {
  reasonLabel,
  RETURN_STATUSES,
  ReturnPermissions,
  returnStatusBadge,
  returnStatusLabel,
  SalesReturnPage,
  SalesReturnSearch,
  SalesReturnStatus,
} from '../returns.models';
import { ReturnsService } from '../returns.service';

type LoadState = { status: 'loading' } | { status: 'error' } | { status: 'ready'; page: SalesReturnPage };

@Component({
  selector: 'app-return-list',
  imports: [DatePipe, DecimalPipe, ReactiveFormsModule, RouterLink],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">Billing</p>
        <h1>Sales returns</h1>
        <p>Goods returned against invoices, their approval, and how each was settled: refund, credit or replacement.</p>
      </div>
      @if (can(permissions.create)) {
        <div class="ui-actions"><a class="ui-btn" routerLink="/returns/new">+ New return</a></div>
      }
    </header>

    <section class="ui-card">
      <form [formGroup]="form" (ngSubmit)="applyFilters()" class="ui-toolbar">
        <label class="ui-field">Return or invoice no.<input formControlName="number" placeholder="RET-000001" /></label>
        <label class="ui-field">Customer<input formControlName="customer" placeholder="Customer name" /></label>
        <label class="ui-field">Status
          <select formControlName="status">
            <option value="">All</option>
            @for (status of statuses; track status.value) { <option [value]="status.value">{{ status.label }}</option> }
          </select>
        </label>
        <label class="ui-field">From<input formControlName="fromDate" type="date" /></label>
        <label class="ui-field">To<input formControlName="toDate" type="date" /></label>
        <div class="ui-actions">
          <button class="ui-btn ui-btn-secondary" type="submit">Apply filters</button>
          <button class="ui-btn ui-btn-secondary" type="button" (click)="clearFilters()">Clear</button>
        </div>
      </form>

      @if (failed()) {
        <p class="ui-alert" role="alert">Returns could not be loaded. <button class="ui-btn ui-btn-secondary" type="button" (click)="retry()">Retry</button></p>
      } @else if (page(); as result) {
        @if (result.items.length) {
          <table class="ui-table ui-table-stack" [attr.aria-busy]="loading()">
            <thead>
              <tr><th>Return</th><th>Customer</th><th>Invoice</th><th>Date</th><th>Reason</th><th>Status</th><th class="ui-num">Value</th><th class="ui-num">Settled</th></tr>
            </thead>
            <tbody>
              @for (item of result.items; track item.salesReturnId) {
                <tr>
                  <td><a [routerLink]="['/returns', item.salesReturnId]">{{ item.returnNumber }}</a></td>
                  <td data-label="Customer">{{ item.customerName }}</td>
                  <td data-label="Invoice"><a [routerLink]="['/invoices', item.invoiceId]">{{ item.invoiceNumber }}</a></td>
                  <td data-label="Date">{{ item.returnDate | date: 'mediumDate' }}</td>
                  <td data-label="Reason">{{ reason(item.reasonCode) }}</td>
                  <td data-label="Status"><span [class]="badge(item.status)">{{ label(item.status) }}</span></td>
                  <td data-label="Value" class="ui-num">{{ item.totalAmount | number: '1.2-2' }}</td>
                  <td data-label="Settled" class="ui-num">{{ item.resolvedAmount | number: '1.2-2' }}</td>
                </tr>
              }
            </tbody>
          </table>
          <div class="ui-pager">
            <span>{{ result.totalCount }} return{{ result.totalCount === 1 ? '' : 's' }} worth ₹{{ result.totalAmount | number: '1.2-2' }} · page {{ result.page }} of {{ result.totalPages }}</span>
            <div class="ui-actions">
              <button class="ui-btn ui-btn-secondary" type="button" [disabled]="result.page <= 1 || loading()" (click)="setPage(result.page - 1)">Previous</button>
              <button class="ui-btn ui-btn-secondary" type="button" [disabled]="result.page >= result.totalPages || loading()" (click)="setPage(result.page + 1)">Next</button>
            </div>
          </div>
        } @else {
          <div class="ui-empty"><strong>No returns found.</strong>Start a return from an invoice, or change the filters.</div>
        }
      } @else {
        <p class="ui-muted" aria-live="polite">Loading returns…</p>
      }
    </section>
  `,
})
export class ReturnListComponent {
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly service = inject(ReturnsService);
  private readonly auth = inject(AuthenticationService);

  protected readonly permissions = ReturnPermissions;
  protected readonly statuses = RETURN_STATUSES;
  protected readonly label = returnStatusLabel;
  protected readonly badge = returnStatusBadge;
  protected readonly reason = reasonLabel;
  protected readonly can = (code: string) => this.auth.hasPermission(code);

  private readonly initialStatus = (inject(ActivatedRoute).snapshot.queryParamMap.get('status') ?? '') as SalesReturnStatus | '';
  protected readonly form = this.fb.group({ number: '', customer: '', status: this.initialStatus as string, fromDate: '', toDate: '' });
  protected readonly criteria = signal<SalesReturnSearch>({ status: this.initialStatus, page: 1, pageSize: 20 });
  private readonly refreshCount = signal(0);
  private readonly state = toSignal(
    toObservable(computed(() => ({ criteria: this.criteria(), refresh: this.refreshCount() }))).pipe(
      switchMap(({ criteria }) =>
        this.service.search(criteria).pipe(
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
    this.criteria.set({
      number: value.number.trim() || undefined,
      customer: value.customer.trim() || undefined,
      status: value.status as SalesReturnStatus | '',
      fromDate: value.fromDate || undefined,
      toDate: value.toDate || undefined,
      page: 1,
      pageSize: 20,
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
