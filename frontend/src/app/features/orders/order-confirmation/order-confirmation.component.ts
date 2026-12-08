import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { OrderListItem, OrderPage } from '../order.models';
import { OrderService } from '../order.service';

@Component({
  selector: 'app-order-confirmation',
  imports: [DatePipe, DecimalPipe, ReactiveFormsModule, RouterLink],
  templateUrl: './order-confirmation.component.html',
})
export class OrderConfirmationComponent {
  private readonly service = inject(OrderService);
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly destroyRef = inject(DestroyRef);

  protected readonly page = signal<OrderPage | null>(null);
  protected readonly reason = this.fb.control('');
  protected readonly loading = signal(true);
  protected readonly busyOrderId = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);

  constructor() { this.load(); }

  protected load(): void {
    this.loading.set(true);
    this.service.search({ status: 'pending_confirmation', page: 1, pageSize: 50 })
      .pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
        next: (page) => { this.page.set(page); this.loading.set(false); },
        error: () => { this.loading.set(false); this.error.set('Orders waiting for confirmation could not be loaded.'); },
      });
  }

  protected confirm(order: OrderListItem): void {
    this.busyOrderId.set(order.orderId);
    this.error.set(null);
    this.service.confirm(order.orderId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => { this.busyOrderId.set(null); this.load(); },
      error: () => { this.busyOrderId.set(null); this.error.set(`Order ${order.orderNumber} could not be confirmed.`); },
    });
  }

  protected reject(order: OrderListItem): void {
    const reason = this.reason.value.trim();
    if (!reason) { this.error.set('Enter a rejection reason before rejecting an order.'); return; }
    this.busyOrderId.set(order.orderId);
    this.error.set(null);
    this.service.reject(order.orderId, reason).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => { this.busyOrderId.set(null); this.reason.setValue(''); this.load(); },
      error: () => { this.busyOrderId.set(null); this.error.set(`Order ${order.orderNumber} could not be rejected.`); },
    });
  }
}
