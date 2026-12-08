import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { catchError, map, of, startWith, switchMap } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { BillingPermissions, PaymentMethod, PaymentPage, PaymentSearch } from '../../billing/billing.models';
import { PaymentService } from '../payment.service';

type LoadState = { status: 'loading' } | { status: 'error' } | { status: 'ready'; page: PaymentPage };

@Component({
  selector: 'app-payment-list',
  imports: [DatePipe, DecimalPipe, ReactiveFormsModule, RouterLink],
  templateUrl: './payment-list.component.html',
})
export class PaymentListComponent {
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly service = inject(PaymentService);
  private readonly auth = inject(AuthenticationService);

  protected readonly permissions = BillingPermissions;
  protected readonly can = (code: string) => this.auth.hasPermission(code);
  protected readonly methods = toSignal(this.service.methods(true).pipe(catchError(() => of([] as PaymentMethod[]))), {
    initialValue: [] as PaymentMethod[],
  });
  protected readonly form = this.fb.group({
    customer: '',
    paymentMethodId: '',
    status: '',
    fromDate: '',
    toDate: '',
    hasUnallocated: false,
  });
  protected readonly criteria = signal<PaymentSearch>({ page: 1, pageSize: 20 });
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
      customer: value.customer.trim() || undefined,
      paymentMethodId: value.paymentMethodId || undefined,
      status: value.status as PaymentSearch['status'],
      fromDate: value.fromDate || undefined,
      toDate: value.toDate || undefined,
      hasUnallocated: value.hasUnallocated || undefined,
      page: 1,
      pageSize: 20,
    });
  }

  protected setPage(page: number): void {
    this.criteria.update((value) => ({ ...value, page }));
  }

  protected retry(): void {
    this.refreshCount.update((value) => value + 1);
  }
}
