import { Component, computed, DestroyRef, inject, input, OnChanges, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { catchError, debounceTime, distinctUntilChanged, map, of, switchMap } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { problemDetail } from '../../../shared/validation/form-validators';
import { Customer, CustomerListItem } from '../../customers/customer.models';
import { CustomerService } from '../../customers/customer.service';
import { formatMoney } from '../../pricing/pricing.models';
import { CustomerPriceListAssignmentComponent } from '../customer-price-list-assignment/customer-price-list-assignment.component';
import { CustomerPricePreviewComponent } from '../customer-price-preview/customer-price-preview.component';
import { CustomerPricingFormComponent } from '../customer-pricing-form/customer-pricing-form.component';
import { CustomerPricingPermissions, CustomerSkuPrice, quantityRange } from '../customer-pricing.models';
import { CustomerPricingService } from '../customer-pricing.service';

/**
 * Customer pricing: find a customer, then see their special prices next to the standard price, their price list,
 * and a live price preview. Special prices are added and edited here.
 */
@Component({
  selector: 'app-customer-pricing-list',
  imports: [ReactiveFormsModule, RouterLink, CustomerPricingFormComponent, CustomerPriceListAssignmentComponent, CustomerPricePreviewComponent],
  templateUrl: './customer-pricing-list.component.html',
})
export class CustomerPricingListComponent implements OnChanges {
  /** Route parameter: the selected customer. */
  readonly customerId = input<string>();

  private readonly service = inject(CustomerPricingService);
  private readonly customers = inject(CustomerService);
  private readonly auth = inject(AuthenticationService);
  private readonly router = inject(Router);

  protected readonly permissions = CustomerPricingPermissions;
  protected readonly can = (code: string) => this.auth.hasPermission(code);
  protected readonly money = formatMoney;
  protected readonly range = quantityRange;
  protected readonly search = new FormControl('', { nonNullable: true });
  protected readonly matches = signal<CustomerListItem[] | null>(null);
  protected readonly customer = signal<Customer | null>(null);
  protected readonly prices = signal<CustomerSkuPrice[] | null>(null);
  protected readonly includeInactive = signal(false);
  protected readonly editing = signal<CustomerSkuPrice | 'new' | null>(null);
  protected readonly message = signal<{ text: string; error: boolean } | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly editingRule = computed(() => {
    const e = this.editing();
    return e === 'new' || e === null ? null : e;
  });

  constructor() {
    this.search.valueChanges
      .pipe(
        map((v) => v.trim()),
        debounceTime(300),
        distinctUntilChanged(),
        switchMap((term) => (term.length < 2 ? of(null) : this.customers.search({ search: term, scope: 'shop', isActive: true, pageSize: 10 }).pipe(map((p) => p.items), catchError(() => of([]))))),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe((items) => this.matches.set(items));
  }

  ngOnChanges(): void {
    const id = this.customerId();
    this.customer.set(null);
    this.prices.set(null);
    this.editing.set(null);
    if (!id) return;
    this.customers.get(id).subscribe({
      next: (c) => this.customer.set(c),
      error: (e) => this.loadError.set(e?.status === 404 ? 'This customer does not exist.' : problemDetail(e)),
    });
    this.loadPrices();
  }

  protected select(customer: CustomerListItem): void {
    this.matches.set(null);
    this.search.setValue('', { emitEvent: false });
    this.router.navigate(['/customer-pricing', customer.customerId]);
  }

  protected loadPrices(): void {
    const id = this.customerId();
    if (!id) return;
    this.service.customerPrices(id, this.includeInactive()).subscribe({ next: (p) => this.prices.set(p), error: (e) => this.loadError.set(problemDetail(e)) });
  }

  protected toggleInactive(value: boolean): void {
    this.includeInactive.set(value);
    this.loadPrices();
  }

  protected onSaved(rule: CustomerSkuPrice): void {
    this.editing.set(null);
    this.message.set({ text: `Saved special price ${formatMoney(rule.sellingPrice, rule.currencyCode)} for ${rule.sku.skuCode}.`, error: false });
    this.loadPrices();
  }

  protected toggle(rule: CustomerSkuPrice): void {
    const reason = prompt(`${rule.isActive ? 'Deactivate' : 'Reactivate'} the special price for ${rule.sku.skuCode}? Give a reason:`)?.trim();
    if (!reason) return;
    this.service.setCustomerPriceActivation(rule.customerSkuPriceId, !rule.isActive, reason).subscribe({
      next: () => {
        this.message.set({ text: rule.isActive ? 'Special price deactivated.' : 'Special price reactivated.', error: false });
        this.loadPrices();
      },
      error: (e) => this.message.set({ text: problemDetail(e), error: true }),
    });
  }
}
