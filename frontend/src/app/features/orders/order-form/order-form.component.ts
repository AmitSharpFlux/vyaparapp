import { Component, computed, DestroyRef, inject, OnInit, signal } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormArray, FormBuilder, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { catchError, debounceTime, distinctUntilChanged, from, map, Observable, of, startWith, switchMap } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { CustomerService } from '../../customers/customer.service';
import { CustomerListItem, CustomerType } from '../../customers/customer.models';
import { ProductSkuService } from '../../products/product-sku.service';
import { ProductSku } from '../../products/product-sku.models';
import { BulkOrderService } from '../bulk-order.service';
import { CreateOrderInput, Order, OrderItemInput, OrderPermissions } from '../order.models';
import { OrderService } from '../order.service';
import { TranslatePipe } from '../../../core/i18n/translate.pipe';
import { translate } from '../../../core/i18n/translation.service';
import { ConnectivityService } from '../../../core/pwa/connectivity.service';
import { ToastService } from '../../../core/pwa/toast.service';
import { OfflineCatalogueService } from '../offline/offline-catalogue.service';
import { OfflineDraftService } from '../offline/offline-draft.service';

@Component({
  selector: 'app-order-form',
  imports: [ReactiveFormsModule, RouterLink, TranslatePipe],
  templateUrl: './order-form.component.html',
})
export class OrderFormComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly orderService = inject(OrderService);
  private readonly bulkOrderService = inject(BulkOrderService);
  private readonly customerService = inject(CustomerService);
  private readonly skuService = inject(ProductSkuService);
  private readonly auth = inject(AuthenticationService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly connectivity = inject(ConnectivityService);
  private readonly offlineCatalogue = inject(OfflineCatalogueService);
  private readonly offlineDrafts = inject(OfflineDraftService);
  private readonly toasts = inject(ToastService);

  protected readonly permissions = OrderPermissions;
  protected readonly can = (code: string) => this.auth.hasPermission(code);
  protected readonly order = signal<Order | null>(null);
  protected readonly orderId = signal<string | null>(null);
  protected readonly bulkMode = signal(false);
  protected readonly customerSearch = this.fb.nonNullable.control('');
  protected readonly skuSearch = this.fb.nonNullable.control('');
  protected readonly customers = signal<CustomerListItem[]>([]);
  protected readonly customerTypes = signal<CustomerType[]>([]);
  protected readonly skuCandidates = signal<ProductSku[]>([]);
  protected readonly selectedCustomerId = signal<string | null>(null);
  protected readonly selectedCustomerLabel = signal('');
  protected readonly newCustomerMode = signal(false);
  protected readonly loading = signal(false);
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly skuError = signal<string | null>(null);
  private readonly skuLabels = new Map<string, string>();
  /**
   * Offline, a new (non-bulk) order is saved on this device as a draft and synced later. Editing existing orders,
   * bulk orders and new customers need the server, so they stay unavailable offline.
   */
  protected readonly offlineDraftMode = computed(() => !this.connectivity.online() && !this.orderId() && !this.bulkMode());

  protected readonly form = this.fb.group({
    fulfillmentType: this.fb.nonNullable.control<'delivery' | 'collection'>('collection'),
    expectedFulfillmentDate: this.fb.nonNullable.control(''),
    placeOfSupplyState: this.fb.nonNullable.control(''),
    note: this.fb.nonNullable.control('', Validators.maxLength(2000)),
    addressLine1: this.fb.nonNullable.control(''),
    addressLine2: this.fb.nonNullable.control(''),
    city: this.fb.nonNullable.control(''),
    state: this.fb.nonNullable.control(''),
    pinCode: this.fb.nonNullable.control(''),
    contactName: this.fb.nonNullable.control(''),
    contactPhone: this.fb.nonNullable.control(''),
    newCustomerName: this.fb.nonNullable.control(''),
    newCustomerMobile: this.fb.nonNullable.control(''),
    customerTypeId: this.fb.nonNullable.control(''),
    billingAddressLine1: this.fb.nonNullable.control(''),
    billingCity: this.fb.nonNullable.control(''),
    billingState: this.fb.nonNullable.control(''),
    billingCountry: this.fb.nonNullable.control('India'),
    billingPinCode: this.fb.nonNullable.control(''),
    items: this.fb.array<FormGroup>([]),
  });

  protected get items(): FormArray<FormGroup> {
    return this.form.controls.items;
  }

  constructor() {
    this.customerService.types().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (types) => this.customerTypes.set(types),
      error: () => { if (this.connectivity.online()) this.error.set('Customer types could not be loaded.'); },
    });
    this.customerSearch.valueChanges.pipe(
      startWith(''),
      debounceTime(250),
      map((value) => value.trim()),
      distinctUntilChanged(),
      switchMap((search) => this.connectivity.online()
        ? this.customerService.search({ search: search || undefined, scope: 'shop', isActive: true, page: 1, pageSize: 15 })
            .pipe(catchError((error: unknown) => isOffline(error) ? this.offlineCustomers(search) : of(null)))
        : this.offlineCustomers(search)),
      takeUntilDestroyed(this.destroyRef),
    ).subscribe((result) => {
      if (result) this.customers.set(result.items);
    });
    this.skuSearch.valueChanges.pipe(
      debounceTime(250),
      map((value) => value.trim()),
      distinctUntilChanged(),
      switchMap((search) => !search
        ? of(null)
        : this.connectivity.online()
          ? this.skuService.search({ search, isActive: true, page: 1, pageSize: 20 })
              .pipe(catchError((error: unknown) => isOffline(error) ? this.offlineSkus(search) : of(null)))
          : this.offlineSkus(search)),
      takeUntilDestroyed(this.destroyRef),
    ).subscribe((result) => {
      this.skuCandidates.set(result?.items ?? []);
      this.skuError.set(result
        ? (this.offlineDraftMode() && !result.items.length && !this.offlineCatalogue.info().skus ? translate('drafts.noCatalogue') : null)
        : 'Enter a search term to find an exact SKU.');
    });
  }

  ngOnInit(): void {
    this.bulkMode.set(this.route.snapshot.data['bulkOrder'] === true);
    const id = this.route.snapshot.paramMap.get('orderId');
    if (!id) {
      void this.offlineCatalogue.refreshInfo();
      return;
    }
    this.orderId.set(id);
    this.loading.set(true);
    const request = this.bulkMode()
      ? this.bulkOrderService.get(id).pipe(map((bulk) => bulk.order))
      : this.orderService.get(id);
    request.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (order) => {
        this.order.set(order);
        this.selectedCustomerId.set(order.customerId);
        this.selectedCustomerLabel.set(order.customerName);
        this.form.patchValue({
          fulfillmentType: order.fulfillmentType,
          expectedFulfillmentDate: order.expectedFulfillmentDate ?? '',
          placeOfSupplyState: order.placeOfSupplyState ?? '',
          addressLine1: order.deliveryAddress?.addressLine1 ?? '',
          addressLine2: order.deliveryAddress?.addressLine2 ?? '',
          city: order.deliveryAddress?.city ?? '',
          state: order.deliveryAddress?.state ?? '',
          pinCode: order.deliveryAddress?.pinCode ?? '',
          contactName: order.deliveryAddress?.contactName ?? '',
          contactPhone: order.deliveryAddress?.contactPhone ?? '',
        });
        for (const item of order.items) {
          this.skuLabels.set(item.productSkuId, `${item.productName} · ${item.variant ? item.variant + ' · ' : ''}${item.packaging ?? ''} (${item.skuCode})`);
          this.addLine(item.productSkuId, item.quantity, item.manualDiscountPercent || null, item.overrideUnitPrice, item.adjustmentReason);
        }
        this.loading.set(false);
      },
      error: () => {
        this.loading.set(false);
        this.error.set('Order could not be loaded.');
      },
    });
  }

  protected selectCustomer(customer: CustomerListItem): void {
    this.selectedCustomerId.set(customer.customerId);
    this.selectedCustomerLabel.set(`${customer.customerName} · ${customer.customerCode}`);
    this.customerSearch.setValue('');
    this.customers.set([]);
    this.newCustomerMode.set(false);
    this.form.controls.customerTypeId.setValue('');
    this.form.controls.newCustomerName.setValue('');
  }

  protected chooseNewCustomer(): void {
    this.newCustomerMode.set(true);
    this.selectedCustomerId.set(null);
    this.selectedCustomerLabel.set('');
    this.customers.set([]);
  }

  protected chooseExistingCustomer(): void {
    this.newCustomerMode.set(false);
    this.selectedCustomerId.set(null);
    this.selectedCustomerLabel.set('');
  }

  protected selectSku(sku: ProductSku): void {
    if (!sku.isSellable) return;
    if (this.items.controls.some((line) => line.controls['productSkuId']?.value === sku.productSkuId)) {
      this.skuError.set('That exact SKU is already on this order; update its quantity instead.');
      return;
    }
    this.skuLabels.set(sku.productSkuId, `${sku.displayName} (${sku.skuCode})`);
    this.addLine(sku.productSkuId, sku.minOrderQuantity, null, null, null);
    this.skuSearch.setValue('');
    this.skuCandidates.set([]);
    this.skuError.set(null);
  }

  protected removeLine(index: number): void {
    this.items.removeAt(index);
  }

  protected labelFor(skuId: string): string {
    return this.skuLabels.get(skuId) ?? skuId;
  }

  protected save(): void {
    if (this.loading() || this.saving()) return;
    if (this.form.invalid || !this.items.length || (!this.newCustomerMode() && !this.orderId() && !this.selectedCustomerId())) {
      this.form.markAllAsTouched();
      this.error.set('Select a customer and exact SKU for every line, then check the required fields.');
      return;
    }
    const value = this.form.getRawValue();
    const lines = value.items.map((row) => ({
      productSkuId: String(row['productSkuId']),
      quantity: Number(row['quantity']),
      discountPercent: row['discountPercent'] === null || row['discountPercent'] === '' ? null : Number(row['discountPercent']),
      overrideUnitPrice: row['overrideUnitPrice'] === null || row['overrideUnitPrice'] === '' ? null : Number(row['overrideUnitPrice']),
      adjustmentReason: String(row['adjustmentReason'] ?? '').trim() || null,
    } satisfies OrderItemInput));
    const deliveryAddress = value.fulfillmentType === 'delivery'
      ? {
          addressLine1: value.addressLine1,
          addressLine2: value.addressLine2 || null,
          city: value.city,
          state: value.state,
          pinCode: value.pinCode,
          contactName: value.contactName || null,
          contactPhone: value.contactPhone || null,
        }
      : null;
    const input = {
      customerId: this.newCustomerMode() ? null : this.selectedCustomerId(),
      newCustomer: this.newCustomerMode() ? {
        customerName: value.newCustomerName.trim(),
        mobileNumber: value.newCustomerMobile.trim(),
        customerTypeId: value.customerTypeId,
        billingAddressLine1: value.billingAddressLine1.trim(),
        city: value.billingCity.trim(),
        state: value.billingState.trim(),
        country: value.billingCountry.trim(),
        pinCode: value.billingPinCode.trim(),
        confirmDuplicate: false,
      } : null,
      fulfillmentType: value.fulfillmentType,
      expectedFulfillmentDate: value.expectedFulfillmentDate || null,
      placeOfSupplyState: value.placeOfSupplyState.trim() || null,
      deliveryAddress,
      items: lines,
      note: value.note.trim() || null,
    } satisfies CreateOrderInput & { expectedFulfillmentDate: string | null };
    if (!this.newCustomerMode() && !this.orderId() && !input.customerId) {
      this.error.set('Select a customer from the exact search results.');
      return;
    }
    if (this.newCustomerMode() && (!input.newCustomer?.customerTypeId || !input.newCustomer.customerName || !input.newCustomer.mobileNumber)) {
      this.error.set('Complete the new customer name, mobile, type and billing address.');
      return;
    }
    if (this.newCustomerMode() && (!input.newCustomer?.billingAddressLine1 || !input.newCustomer.city
        || !input.newCustomer.state || !input.newCustomer.country || !input.newCustomer.pinCode)) {
      this.error.set('Complete all required customer billing address fields.');
      return;
    }
    if (value.fulfillmentType === 'delivery' && (!value.addressLine1.trim() || !value.city.trim()
        || !value.state.trim() || !value.pinCode.trim())) {
      this.error.set('Complete the delivery address before saving.');
      return;
    }
    if (this.offlineDraftMode()) {
      void this.saveOffline(input);
      return;
    }
    this.saving.set(true);
    this.error.set(null);
    const bulkInput = { ...input, customerId: this.order()?.customerId ?? input.customerId };
    const request = this.bulkMode()
      ? (this.orderId()
          ? this.bulkOrderService.update(this.orderId()!, bulkInput).pipe(map((bulk) => bulk.order))
          : this.bulkOrderService.create(input).pipe(map((bulk) => bulk.order)))
      : (this.orderId()
          ? this.orderService.update(this.orderId()!, { ...input, customerId: this.order()?.customerId ?? null })
          : this.orderService.create(input));
    request.subscribe({
      next: (order) => {
        this.saving.set(false);
        void this.router.navigate(this.bulkMode() ? ['/orders/bulk', order.orderId] : ['/orders', order.orderId]);
      },
      error: (error: unknown) => {
        this.saving.set(false);
        // The connection dropped while saving a new order: keep it as an offline draft instead of losing it.
        if (isOffline(error) && !this.orderId() && !this.bulkMode() && !this.newCustomerMode()) {
          void this.saveOffline(input);
          return;
        }
        this.error.set(serverMessage(error) ?? 'Order could not be saved. Check customer, SKU and pricing details.');
      },
    });
  }

  /** Saves the order on this device; it is created on the server as a draft when the connection returns. */
  private async saveOffline(input: CreateOrderInput & { expectedFulfillmentDate: string | null }): Promise<void> {
    if (this.newCustomerMode() || input.newCustomer) {
      this.error.set(translate('drafts.newCustomerOffline'));
      return;
    }
    this.saving.set(true);
    try {
      await this.offlineDrafts.save(input, this.selectedCustomerLabel(), input.items.map((line) => `${this.labelFor(line.productSkuId)} × ${line.quantity}`));
      this.toasts.show(translate('drafts.savedOffline'), { tone: 'success' });
      void this.router.navigate(['/orders/offline-drafts']);
    } catch {
      this.error.set(translate('common.somethingWrong'));
    } finally {
      this.saving.set(false);
    }
  }

  private offlineCustomers(search: string): Observable<{ items: CustomerListItem[] }> {
    return from(this.offlineCatalogue.searchCustomers(search)).pipe(map((items) => ({ items })));
  }

  private offlineSkus(search: string): Observable<{ items: ProductSku[] }> {
    return from(this.offlineCatalogue.searchSkus(search)).pipe(map((items) => ({ items })));
  }

  private addLine(
    productSkuId: string,
    quantity: number,
    discountPercent: number | null,
    overrideUnitPrice: number | null,
    adjustmentReason: string | null,
  ): void {
    this.items.push(this.fb.group({
      productSkuId: this.fb.nonNullable.control(productSkuId, Validators.required),
      quantity: this.fb.nonNullable.control(quantity, [Validators.required, Validators.min(0.0001)]),
      discountPercent: this.fb.control<number | null>(discountPercent),
      overrideUnitPrice: this.fb.control<number | null>(overrideUnitPrice),
      adjustmentReason: this.fb.nonNullable.control(adjustmentReason ?? ''),
    }));
  }

}

function isOffline(error: unknown): boolean {
  return error instanceof HttpErrorResponse && error.status === 0;
}

function serverMessage(error: unknown): string | null {
  if (!error || typeof error !== 'object') return null;
  const body = (error as { error?: { detail?: string; title?: string } }).error;
  return body?.detail ?? body?.title ?? null;
}
