import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { catchError, map, of, startWith, switchMap } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import {
  BillingPermissions,
  INVOICE_PAYMENT_STATUSES,
  InvoicePage,
  InvoicePaymentStatus,
  InvoiceSearch,
  paymentStatusBadge,
  paymentStatusLabel,
} from '../billing.models';
import { InvoiceService } from '../invoice.service';

type LoadState = { status: 'loading' } | { status: 'error' } | { status: 'ready'; page: InvoicePage };

@Component({
  selector: 'app-invoice-list',
  imports: [DatePipe, DecimalPipe, ReactiveFormsModule, RouterLink],
  templateUrl: './invoice-list.component.html',
})
export class InvoiceListComponent {
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly service = inject(InvoiceService);
  private readonly auth = inject(AuthenticationService);
  private readonly route = inject(ActivatedRoute);

  protected readonly permissions = BillingPermissions;
  protected readonly statuses = INVOICE_PAYMENT_STATUSES;
  protected readonly statusLabel = paymentStatusLabel;
  protected readonly statusBadge = paymentStatusBadge;
  protected readonly can = (code: string) => this.auth.hasPermission(code);

  private readonly initialStatus = (this.route.snapshot.queryParamMap.get('paymentStatus') ?? '') as InvoicePaymentStatus | '';
  protected readonly form = this.fb.group({
    invoiceNumber: '',
    customer: '',
    paymentStatus: this.initialStatus as string,
    fromDate: '',
    toDate: '',
    dueFrom: '',
    dueTo: '',
  });
  protected readonly criteria = signal<InvoiceSearch>({ paymentStatus: this.initialStatus, page: 1, pageSize: 20 });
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
      invoiceNumber: value.invoiceNumber.trim() || undefined,
      customer: value.customer.trim() || undefined,
      paymentStatus: value.paymentStatus as InvoicePaymentStatus | '',
      fromDate: value.fromDate || undefined,
      toDate: value.toDate || undefined,
      dueFrom: value.dueFrom || undefined,
      dueTo: value.dueTo || undefined,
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
