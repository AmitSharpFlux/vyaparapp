import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { catchError, map, of, startWith, switchMap } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { OrderPage, OrderPermissions, OrderSearch, OrderStatus } from '../order.models';
import { OrderService } from '../order.service';

type LoadState = { status: 'loading' } | { status: 'error' } | { status: 'ready'; page: OrderPage };

@Component({
  selector: 'app-order-list',
  imports: [DatePipe, DecimalPipe, ReactiveFormsModule, RouterLink],
  templateUrl: './order-list.component.html',
})
export class OrderListComponent {
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly service = inject(OrderService);
  private readonly auth = inject(AuthenticationService);

  protected readonly permissions = OrderPermissions;
  protected readonly can = (code: string) => this.auth.hasPermission(code);
  protected readonly form = this.fb.group({
    orderNumber: '',
    customer: '',
    status: '',
    paymentStatus: '',
    fromDate: '',
    toDate: '',
  });
  protected readonly criteria = signal<OrderSearch>({ page: 1, pageSize: 20 });
  protected readonly refreshCount = signal(0);
  private readonly state = toSignal(
    toObservable(computed(() => ({ criteria: this.criteria(), refreshCount: this.refreshCount() }))).pipe(
      switchMap(({ criteria }) => this.service.search(criteria).pipe(
        map((page): LoadState => ({ status: 'ready', page })),
        catchError(() => of<LoadState>({ status: 'error' })),
        startWith<LoadState>({ status: 'loading' }),
      )),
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
      orderNumber: value.orderNumber || undefined,
      customer: value.customer || undefined,
      status: value.status as OrderStatus | '',
      paymentStatus: value.paymentStatus as OrderSearch['paymentStatus'],
      fromDate: value.fromDate || undefined,
      toDate: value.toDate || undefined,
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

  protected statusLabel(status: string): string {
    return status.replaceAll('_', ' ');
  }
}
