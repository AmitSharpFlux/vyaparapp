import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { BulkOrderPage, BulkOrderSearch } from '../bulk-order.models';
import { BulkOrderService } from '../bulk-order.service';
import { OrderPermissions } from '../order.models';

@Component({
  selector: 'app-bulk-order-list',
  imports: [DatePipe, DecimalPipe, ReactiveFormsModule, RouterLink],
  templateUrl: './bulk-order-list.component.html',
})
export class BulkOrderListComponent {
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly service = inject(BulkOrderService);
  private readonly auth = inject(AuthenticationService);

  protected readonly permissions = OrderPermissions;
  protected readonly can = (code: string) => this.auth.hasPermission(code);
  protected readonly form = this.fb.group({
    orderNumber: '',
    customer: '',
    status: '',
  });
  protected readonly page = signal<BulkOrderPage | null>(null);
  protected readonly criteria = signal<BulkOrderSearch>({ page: 1, pageSize: 20 });
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);

  constructor() {
    this.load();
  }

  protected applyFilters(): void {
    const value = this.form.getRawValue();
    this.criteria.set({
      orderNumber: value.orderNumber || undefined,
      customer: value.customer || undefined,
      status: value.status as BulkOrderSearch['status'],
      page: 1,
      pageSize: 20,
    });
    this.load();
  }

  protected setPage(page: number): void {
    this.criteria.update((value) => ({ ...value, page }));
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.service.search(this.criteria()).subscribe({
      next: (result) => {
        this.page.set(result);
        this.loading.set(false);
      },
      error: () => {
        this.error.set('Bulk orders could not be loaded.');
        this.loading.set(false);
      },
    });
  }

  protected statusLabel(status: string): string {
    return status.replaceAll('_', ' ');
  }
}
