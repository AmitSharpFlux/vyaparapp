import { DatePipe } from '@angular/common';
import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Order } from '../order.models';
import { OrderService } from '../order.service';

@Component({
  selector: 'app-order-history',
  imports: [DatePipe, RouterLink],
  templateUrl: './order-history.component.html',
})
export class OrderHistoryComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly service = inject(OrderService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly order = signal<Order | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);

  constructor() {
    const orderId = this.route.snapshot.paramMap.get('orderId');
    if (!orderId) {
      this.loading.set(false);
      this.error.set('Order ID is missing.');
      return;
    }
    this.service.get(orderId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (order) => { this.order.set(order); this.loading.set(false); },
      error: () => { this.loading.set(false); this.error.set('Order history could not be loaded.'); },
    });
  }

  protected statusLabel(status: string | null): string {
    return status?.replaceAll('_', ' ') ?? 'Created';
  }
}
