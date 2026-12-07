import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { catchError, of } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { problemDetail } from '../../../shared/validation/form-validators';
import { CustomerType } from '../../customers/customer.models';
import { CustomerService } from '../../customers/customer.service';
import { ProductSku } from '../../products/product-sku.models';
import { SkuPickerComponent } from '../../products/sku-picker/sku-picker.component';
import { formatMoney, todayIso } from '../../pricing/pricing.models';
import { CustomerPricingPermissions, CustomerTypePrice, dateProblem, quantityRange, TYPE_RULE_LABELS, TypeRuleType } from '../customer-pricing.models';
import { CustomerPricingService } from '../customer-pricing.service';

/**
 * Prices for all customers of a type (wholesale, distributor…): a fixed price, or a percentage or amount off the
 * customer's base price, with quantity ranges and dates. Overlapping rules need different priorities.
 */
@Component({
  selector: 'app-customer-type-pricing',
  imports: [ReactiveFormsModule, RouterLink, SkuPickerComponent],
  templateUrl: './customer-type-pricing.component.html',
})
export class CustomerTypePricingComponent implements OnInit {
  private readonly service = inject(CustomerPricingService);
  private readonly auth = inject(AuthenticationService);
  protected readonly permissions = CustomerPricingPermissions;
  protected readonly can = (code: string) => this.auth.hasPermission(code);
  protected readonly money = formatMoney;
  protected readonly range = quantityRange;
  protected readonly ruleLabels = TYPE_RULE_LABELS;
  protected readonly ruleTypes = Object.keys(TYPE_RULE_LABELS) as TypeRuleType[];
  protected readonly today = todayIso();
  protected readonly types = toSignal(inject(CustomerService).types().pipe(catchError(() => of([] as CustomerType[]))), { initialValue: [] as CustomerType[] });
  protected readonly typeId = signal('');
  protected readonly rules = signal<CustomerTypePrice[] | null>(null);
  protected readonly failed = signal(false);
  protected readonly editing = signal<CustomerTypePrice | 'new' | null>(null);
  protected readonly sku = signal<ProductSku | null>(null);
  protected readonly busy = signal(false);
  protected readonly message = signal<{ text: string; error: boolean } | null>(null);
  protected readonly selectedType = computed(() => this.types().find((t) => t.customerTypeId === this.typeId()) ?? null);

  protected readonly form = inject(FormBuilder).nonNullable.group({
    ruleType: ['fixed_price' as TypeRuleType],
    value: ['', [Validators.required, Validators.pattern(/^\d+(\.\d{1,2})?$/)]],
    minQuantity: ['', Validators.pattern(/^\d+(\.\d{1,4})?$/)],
    maxQuantity: ['', Validators.pattern(/^\d+(\.\d{1,4})?$/)],
    priority: ['100', [Validators.required, Validators.pattern(/^\d{1,4}$/)]],
    effectiveFrom: [todayIso()],
    effectiveTo: [''],
    description: ['', [Validators.required, Validators.maxLength(500)]],
    reason: [''],
  });

  ngOnInit(): void {
    this.load();
  }

  protected setType(id: string): void {
    this.typeId.set(id);
    this.editing.set(null);
    this.load();
  }

  protected load(): void {
    this.failed.set(false);
    this.service.typePrices(this.typeId() || undefined, true).subscribe({ next: (r) => this.rules.set(r), error: () => this.failed.set(true) });
  }

  protected describe(r: CustomerTypePrice): string {
    if (r.ruleType === 'fixed_price') return formatMoney(r.fixedPrice, r.currencyCode);
    if (r.ruleType === 'percentage_discount') return `${r.discountPercent}% off`;
    return `${formatMoney(r.discountAmount, r.currencyCode)} off`;
  }

  protected startAdd(): void {
    this.form.reset({ ruleType: 'fixed_price', priority: '100', effectiveFrom: this.today });
    this.sku.set(null);
    this.editing.set('new');
  }

  protected startEdit(r: CustomerTypePrice): void {
    this.form.reset({
      ruleType: r.ruleType,
      value: String(r.fixedPrice ?? r.discountPercent ?? r.discountAmount ?? ''),
      minQuantity: r.minQuantity?.toString() ?? '',
      maxQuantity: r.maxQuantity?.toString() ?? '',
      priority: String(r.priority),
      effectiveFrom: r.effectiveFrom,
      effectiveTo: r.effectiveTo ?? '',
      description: r.description,
      reason: '',
    });
    this.editing.set(r);
  }

  /** Percentages must be between 0 and 100; prices and amounts above zero; dates valid. */
  protected problem(): string | null {
    const v = this.form.getRawValue();
    const value = Number(v.value);
    if (v.value && v.ruleType === 'percentage_discount' && (value <= 0 || value >= 100)) return 'A percentage discount must be more than 0 and less than 100.';
    if (v.value && value <= 0) return 'The value must be greater than zero.';
    if (v.minQuantity && v.maxQuantity && Number(v.maxQuantity) < Number(v.minQuantity)) return 'The maximum quantity must not be less than the minimum.';
    const editing = this.editing();
    return dateProblem(v.effectiveFrom, v.effectiveTo, this.today, editing === 'new' || (editing !== null && v.effectiveFrom !== editing.effectiveFrom));
  }

  protected save(): void {
    const editing = this.editing();
    this.form.markAllAsTouched();
    if (editing === 'new' && (!this.typeId() || !this.sku())) {
      this.message.set({ text: 'Choose the customer type and confirm the exact SKU.', error: true });
      return;
    }
    if (editing !== 'new' && editing !== null && !this.form.controls.reason.value.trim()) {
      this.message.set({ text: 'Give a reason for the change.', error: true });
      return;
    }
    if (this.form.invalid || this.problem()) {
      this.message.set({ text: this.problem() ?? 'Check the highlighted values.', error: true });
      return;
    }
    const v = this.form.getRawValue();
    const input = {
      customerTypeId: this.typeId(),
      productSkuId: this.sku()?.productSkuId,
      ruleType: v.ruleType,
      value: Number(v.value),
      minQuantity: v.minQuantity ? Number(v.minQuantity) : null,
      maxQuantity: v.maxQuantity ? Number(v.maxQuantity) : null,
      priority: Number(v.priority),
      effectiveFrom: v.effectiveFrom || null,
      effectiveTo: v.effectiveTo || null,
      description: v.description.trim(),
      reason: v.reason.trim(),
    };
    this.busy.set(true);
    (editing === 'new' ? this.service.createTypePrice(input) : this.service.updateTypePrice(editing!.customerTypeSkuPriceId, input)).subscribe({
      next: () => {
        this.busy.set(false);
        this.editing.set(null);
        this.message.set({ text: 'Customer type rule saved.', error: false });
        this.load();
      },
      error: (e) => {
        this.busy.set(false);
        this.message.set({ text: problemDetail(e), error: true });
      },
    });
  }

  protected toggle(r: CustomerTypePrice): void {
    const reason = prompt(`${r.isActive ? 'Deactivate' : 'Reactivate'} this rule? Give a reason:`)?.trim();
    if (!reason) return;
    this.service.setTypePriceActivation(r.customerTypeSkuPriceId, !r.isActive, reason).subscribe({
      next: () => this.load(),
      error: (e) => this.message.set({ text: problemDetail(e), error: true }),
    });
  }
}
