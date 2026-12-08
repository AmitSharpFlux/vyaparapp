import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { catchError, map, of, startWith, switchMap } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { AGEING_LABELS, BillingPermissions, OutstandingInvoicesPage, paymentStatusBadge, paymentStatusLabel } from '../../billing/billing.models';
import { PaymentService } from '../payment.service';

type LoadState = { status: 'loading' } | { status: 'error' } | { status: 'ready'; page: OutstandingInvoicesPage };

/** Receivables: every issued invoice with money still due, oldest due date first, with an ageing summary. */
@Component({
  selector: 'app-outstanding-invoices',
  imports: [DatePipe, DecimalPipe, ReactiveFormsModule, RouterLink],
  templateUrl: './outstanding-invoices.component.html',
})
export class OutstandingInvoicesComponent {
  private readonly service = inject(PaymentService);
  private readonly auth = inject(AuthenticationService);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly permissions = BillingPermissions;
  protected readonly can = (code: string) => this.auth.hasPermission(code);
  protected readonly ageingLabels = AGEING_LABELS;
  protected readonly statusLabel = paymentStatusLabel;
  protected readonly statusBadge = paymentStatusBadge;
  protected readonly form = this.fb.group({ customer: '', overdueOnly: false });
  protected readonly criteria = signal({ customer: undefined as string | undefined, overdueOnly: false, page: 1, pageSize: 25 });
  private readonly refreshCount = signal(0);
  private readonly state = toSignal(
    toObservable(computed(() => ({ criteria: this.criteria(), refresh: this.refreshCount() }))).pipe(
      switchMap(({ criteria }) =>
        this.service.outstandingInvoices(criteria).pipe(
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
    this.criteria.set({ customer: value.customer.trim() || undefined, overdueOnly: value.overdueOnly, page: 1, pageSize: 25 });
  }

  protected setPage(page: number): void {
    this.criteria.update((value) => ({ ...value, page }));
  }

  protected retry(): void {
    this.refreshCount.update((value) => value + 1);
  }
}
