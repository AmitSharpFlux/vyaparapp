import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { OrderInvoicesPanelComponent } from '../../billing/order-invoices-panel/order-invoices-panel.component';
import { Order, OrderPermissions, OrderStatus } from '../order.models';
import { OrderService } from '../order.service';

@Component({
  selector: 'app-order-detail',
  imports: [DatePipe, DecimalPipe, ReactiveFormsModule, RouterLink, OrderInvoicesPanelComponent],
  templateUrl: './order-detail.component.html',
})
export class OrderDetailComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly service = inject(OrderService);
  private readonly auth = inject(AuthenticationService);
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly destroyRef = inject(DestroyRef);

  protected readonly permissions = OrderPermissions;
  protected readonly can = (code: string) => this.auth.hasPermission(code);
  protected readonly order = signal<Order | null>(null);
  protected readonly loading = signal(true);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly note = this.fb.control('');
  protected readonly cancellable = computed(() => {
    const status = this.order()?.status;
    return !!status && status !== 'completed' && status !== 'cancelled';
  });

  constructor() {
    this.load();
  }

  protected load(): void {
    const id = this.route.snapshot.paramMap.get('orderId');
    if (!id) {
      this.loading.set(false);
      this.error.set('Order ID is missing.');
      return;
    }
    this.loading.set(true);
    this.service.get(id).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (order) => {
        this.order.set(order);
        this.loading.set(false);
      },
      error: () => {
        this.loading.set(false);
        this.error.set('Order could not be loaded.');
      },
    });
  }

  protected submit(): void { this.run((id) => this.service.submit(id, this.note.value || null)); }
  protected confirm(): void { this.run((id) => this.service.confirm(id, this.note.value || null)); }
  protected reject(): void {
    const reason = this.note.value.trim();
    if (!reason) { this.error.set('Enter a reason to reject the order.'); return; }
    this.run((id) => this.service.reject(id, reason));
  }
  protected cancel(): void {
    const reason = this.note.value.trim();
    if (!reason) { this.error.set('Enter a reason to cancel the order.'); return; }
    this.run((id) => this.service.cancel(id, reason));
  }
  protected changeStatus(status: OrderStatus): void {
    this.run((id) => this.service.changeStatus(id, status, this.note.value || null));
  }

  protected statusLabel(status: string): string {
    return status.replaceAll('_', ' ');
  }

  private run(action: (id: string) => ReturnType<OrderService['get']>): void {
    const current = this.order();
    if (!current || this.busy()) return;
    this.busy.set(true);
    this.error.set(null);
    action(current.orderId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (order) => { this.order.set(order); this.busy.set(false); },
      error: (error: unknown) => {
        this.busy.set(false);
        this.error.set(errorMessage(error) ?? 'The order action could not be completed.');
      },
    });
  }
}

function errorMessage(error: unknown): string | null {
  if (!error || typeof error !== 'object') return null;
  const body = (error as { error?: { detail?: string; title?: string } }).error;
  return body?.detail ?? body?.title ?? null;
}
