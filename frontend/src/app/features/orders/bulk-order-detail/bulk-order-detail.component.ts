import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormArray, FormBuilder, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { forkJoin, Observable } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { OrderInvoicesPanelComponent } from '../../billing/order-invoices-panel/order-invoices-panel.component';
import { BulkOrder, BulkOrderAmendment, BulkOrderLineProgress, OrderFulfillment } from '../bulk-order.models';
import { BulkOrderService } from '../bulk-order.service';
import { OrderPermissions } from '../order.models';

@Component({
  selector: 'app-bulk-order-detail',
  imports: [DatePipe, DecimalPipe, ReactiveFormsModule, RouterLink, OrderInvoicesPanelComponent],
  templateUrl: './bulk-order-detail.component.html',
})
export class BulkOrderDetailComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly service = inject(BulkOrderService);
  private readonly auth = inject(AuthenticationService);
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly destroyRef = inject(DestroyRef);

  protected readonly permissions = OrderPermissions;
  protected readonly can = (code: string) => this.auth.hasPermission(code);
  protected readonly bulk = signal<BulkOrder | null>(null);
  protected readonly remaining = signal<BulkOrderLineProgress[]>([]);
  protected readonly fulfillments = signal<OrderFulfillment[]>([]);
  protected readonly amendments = signal<BulkOrderAmendment[]>([]);
  protected readonly selectedFulfillment = signal<OrderFulfillment | null>(null);
  protected readonly hasRemaining = computed(() => this.remaining().some((line) => line.remainingQuantity > 0));
  protected readonly hasActiveFulfillment = computed(() => this.fulfillments().some((item) =>
    item.status === 'pending' || item.status === 'scheduled' || item.status === 'in_progress'));
  protected readonly hasRequestedAmendment = computed(() => this.amendments().some((item) => item.status === 'requested'));
  protected readonly canCloseRemainder = computed(() => {
    const status = this.bulk()?.order.status;
    return status === 'confirmed' || status === 'processing' || status === 'ready_for_collection';
  });
  protected readonly loading = signal(true);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly scheduleForm = this.fb.group({
    scheduledDate: '',
    fulfillmentType: this.fb.control<'delivery' | 'collection'>('collection'),
    notes: '',
    items: this.fb.array<FormGroup>([]),
  });
  protected readonly recordForm = this.fb.group({
    fulfilledDate: this.fb.control(today()),
    notes: '',
    items: this.fb.array<FormGroup>([]),
  });
  protected readonly amendmentForm = this.fb.group({
    reason: this.fb.control(''),
    items: this.fb.array<FormGroup>([]),
  });
  protected readonly cancellationReason = this.fb.control('');
  protected readonly closeReason = this.fb.control('');
  protected readonly rejectReason = this.fb.control('');
  protected readonly reviewRemark = this.fb.control('');

  protected get scheduleItems(): FormArray<FormGroup> {
    return this.scheduleForm.controls.items;
  }
  protected get recordItems(): FormArray<FormGroup> {
    return this.recordForm.controls.items;
  }
  protected get amendmentItems(): FormArray<FormGroup> {
    return this.amendmentForm.controls.items;
  }

  constructor() {
    this.load();
  }

  protected load(): void {
    const id = this.orderId();
    if (!id) {
      this.loading.set(false);
      this.error.set('Bulk order ID is missing.');
      return;
    }
    this.loading.set(true);
    this.error.set(null);
    forkJoin({
      bulk: this.service.get(id),
      remaining: this.service.remaining(id),
      fulfillments: this.service.fulfillments(id),
      amendments: this.service.amendments(id),
    }).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (result) => {
        this.bulk.set(result.bulk);
        this.remaining.set(result.remaining);
        this.fulfillments.set(result.fulfillments);
        this.amendments.set(result.amendments);
        this.resetScheduleLines(result.remaining);
        this.resetAmendmentLines(result.bulk);
        this.loading.set(false);
      },
      error: (error: unknown) => {
        this.loading.set(false);
        this.error.set(serverMessage(error) ?? 'Bulk order details could not be loaded.');
      },
    });
  }

  protected schedule(): void {
    const orderId = this.orderId();
    if (!orderId || this.busy()) return;
    const values = this.scheduleItems.getRawValue() as { orderItemId: string; quantity: number | string }[];
    const items = values
      .map((item) => ({ orderItemId: item.orderItemId, plannedQuantity: Number(item.quantity) }))
      .filter((item) => item.plannedQuantity > 0);
    if (!items.length) {
      this.error.set('Enter a planned quantity for at least one remaining line.');
      return;
    }
    const value = this.scheduleForm.getRawValue();
    this.run(this.service.schedule(orderId, {
      scheduledDate: value.scheduledDate || null,
      fulfillmentType: value.fulfillmentType,
      notes: value.notes.trim() || null,
      items,
    }));
  }

  protected start(fulfillment: OrderFulfillment): void {
    this.run(this.service.start(fulfillment.orderId, fulfillment.orderFulfillmentId));
  }

  protected selectFulfillment(fulfillment: OrderFulfillment): void {
    this.selectedFulfillment.set(fulfillment);
    this.recordItems.clear();
    for (const item of fulfillment.items) {
      this.recordItems.push(this.fb.group({
        orderItemId: item.orderItemId,
        fulfilledQuantity: this.fb.control(item.plannedQuantity),
        plannedQuantity: item.plannedQuantity,
        productName: item.productName,
        skuCode: item.skuCode,
        unit: item.unit,
      }));
    }
  }

  protected record(): void {
    const fulfillment = this.selectedFulfillment();
    if (!fulfillment || this.busy()) return;
    const value = this.recordForm.getRawValue();
    const items = (this.recordItems.getRawValue() as {
      orderItemId: string;
      fulfilledQuantity: number | string;
    }[]).map((item) => ({ orderItemId: item.orderItemId, fulfilledQuantity: Number(item.fulfilledQuantity) }));
    this.run(this.service.record(fulfillment.orderId, fulfillment.orderFulfillmentId, {
      fulfilledDate: value.fulfilledDate,
      notes: value.notes.trim() || null,
      items,
    }));
  }

  protected cancelFulfillment(fulfillment: OrderFulfillment): void {
    const reason = this.cancellationReason.value?.trim() ?? '';
    if (!reason) {
      this.error.set('Enter a reason before cancelling this fulfillment.');
      return;
    }
    this.run(this.service.cancelFulfillment(fulfillment.orderId, fulfillment.orderFulfillmentId, reason));
  }

  protected requestAmendment(): void {
    const orderId = this.orderId();
    const reason = this.amendmentForm.controls.reason.value.trim();
    if (!orderId || !reason || this.busy()) {
      this.error.set('Enter an amendment reason.');
      return;
    }
    const items = (this.amendmentItems.getRawValue() as {
      orderItemId: string;
      requestedQuantity: number | string;
      requestedUnitPrice: number | string;
    }[]).map((item) => ({
      orderItemId: item.orderItemId,
      requestedQuantity: item.requestedQuantity === '' ? null : Number(item.requestedQuantity),
      requestedUnitPrice: item.requestedUnitPrice === '' ? null : Number(item.requestedUnitPrice),
    })).filter((item) => item.requestedQuantity !== null || item.requestedUnitPrice !== null);
    if (!items.length) {
      this.error.set('Enter a new quantity or unit price for at least one line.');
      return;
    }
    this.run(this.service.requestAmendment(orderId, reason, items));
  }

  protected approve(amendment: BulkOrderAmendment): void {
    this.run(this.service.approveAmendment(
      amendment.orderId, amendment.bulkOrderAmendmentId, this.reviewRemark.value?.trim() || null,
    ));
  }

  protected reject(amendment: BulkOrderAmendment): void {
    const reason = this.rejectReason.value?.trim() ?? '';
    if (!reason) {
      this.error.set('Enter a reason before rejecting this amendment.');
      return;
    }
    this.run(this.service.rejectAmendment(amendment.orderId, amendment.bulkOrderAmendmentId, reason));
  }

  protected closeRemaining(): void {
    const orderId = this.orderId();
    const reason = this.closeReason.value?.trim() ?? '';
    if (!orderId || !reason) {
      this.error.set('Enter a reason to close the remaining quantities.');
      return;
    }
    this.run(this.service.closeRemaining(orderId, reason));
  }

  protected statusLabel(status: string): string {
    return status.replaceAll('_', ' ');
  }

  protected closeRecordForm(): void {
    this.selectedFulfillment.set(null);
  }

  protected orderItemLabel(orderItemId: string): string {
    const item = this.bulk()?.order.items.find((line) => line.orderItemId === orderItemId);
    return item ? `${item.productName} · ${item.skuCode}` : orderItemId;
  }

  private resetScheduleLines(lines: BulkOrderLineProgress[]): void {
    this.scheduleItems.clear();
    for (const item of lines) {
      this.scheduleItems.push(this.fb.group({
        orderItemId: item.orderItemId,
        quantity: this.fb.control(Math.max(0, item.remainingQuantity - item.reservedQuantity)),
        productName: item.productName,
        skuCode: item.skuCode,
        unit: item.unit,
        available: Math.max(0, item.remainingQuantity - item.reservedQuantity),
      }));
    }
  }

  private resetAmendmentLines(bulk: BulkOrder): void {
    this.amendmentItems.clear();
    for (const item of bulk.order.items) {
      this.amendmentItems.push(this.fb.group({
        orderItemId: item.orderItemId,
        requestedQuantity: '',
        requestedUnitPrice: '',
        currentQuantity: item.quantity,
        currentUnitPrice: item.unitPrice,
      }));
    }
  }

  private orderId(): string | null {
    return this.route.snapshot.paramMap.get('orderId');
  }

  private run(request: Observable<unknown>): void {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set(null);
    request.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.busy.set(false);
        this.selectedFulfillment.set(null);
        this.cancellationReason.setValue('');
        this.closeReason.setValue('');
        this.rejectReason.setValue('');
        this.reviewRemark.setValue('');
        this.load();
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.error.set(serverMessage(error) ?? 'The bulk-order action could not be completed.');
      },
    });
  }
}

function today(): string {
  const date = new Date();
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`;
}

function serverMessage(error: unknown): string | null {
  if (!error || typeof error !== 'object') return null;
  const body = (error as { error?: { detail?: string; title?: string } }).error;
  return body?.detail ?? body?.title ?? null;
}
