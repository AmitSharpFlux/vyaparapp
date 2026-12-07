import { Component, inject, input, OnInit, output, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { problemDetail } from '../../../shared/validation/form-validators';
import { ProductSku } from '../../products/product-sku.models';
import { SkuPickerComponent } from '../../products/sku-picker/sku-picker.component';
import { formatMoney, todayIso } from '../../pricing/pricing.models';
import { CustomerPricingService } from '../customer-pricing.service';
import { CustomerSkuPrice, dateProblem } from '../customer-pricing.models';

const QUANTITY = /^\d+(\.\d{1,4})?$/;

/**
 * Add or edit one customer-specific price: exact SKU (chosen and confirmed with the SKU picker), price, optional
 * quantity range and dates, and a reason. Overlapping rules are refused by the server and shown as a conflict.
 */
@Component({
  selector: 'app-customer-pricing-form',
  imports: [ReactiveFormsModule, SkuPickerComponent],
  templateUrl: './customer-pricing-form.component.html',
})
export class CustomerPricingFormComponent implements OnInit {
  readonly customerId = input.required<string>();
  /** The rule being edited; absent when adding. */
  readonly rule = input<CustomerSkuPrice | null>(null);
  readonly saved = output<CustomerSkuPrice>();
  readonly cancelled = output<void>();

  private readonly service = inject(CustomerPricingService);
  protected readonly money = formatMoney;
  protected readonly today = todayIso();
  protected readonly sku = signal<ProductSku | null>(null);
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly conflicts = signal<{ sellingPrice: number; minQuantity: number | null; maxQuantity: number | null; effectiveFrom: string; effectiveTo: string | null }[]>([]);

  protected readonly form = inject(FormBuilder).nonNullable.group({
    sellingPrice: ['', [Validators.required, Validators.pattern(/^\d+(\.\d{1,2})?$/)]],
    minQuantity: ['', Validators.pattern(QUANTITY)],
    maxQuantity: ['', Validators.pattern(QUANTITY)],
    effectiveFrom: [todayIso()],
    effectiveTo: [''],
    reason: ['', [Validators.required, Validators.maxLength(500)]],
  });

  ngOnInit(): void {
    const r = this.rule();
    if (r) {
      this.form.patchValue({
        sellingPrice: r.sellingPrice.toFixed(2),
        minQuantity: r.minQuantity?.toString() ?? '',
        maxQuantity: r.maxQuantity?.toString() ?? '',
        effectiveFrom: r.effectiveFrom,
        effectiveTo: r.effectiveTo ?? '',
        reason: '',
      });
    }
  }

  protected problem(): string | null {
    const v = this.form.getRawValue();
    if (v.sellingPrice && Number(v.sellingPrice) <= 0) return 'The price must be greater than zero.';
    if (v.minQuantity && v.maxQuantity && Number(v.maxQuantity) < Number(v.minQuantity)) return 'The maximum quantity must not be less than the minimum.';
    return dateProblem(v.effectiveFrom, v.effectiveTo, this.today, !this.rule() || v.effectiveFrom !== this.rule()!.effectiveFrom);
  }

  protected submit(): void {
    this.error.set(null);
    this.conflicts.set([]);
    this.form.markAllAsTouched();
    if (!this.rule() && !this.sku()) {
      this.error.set('Choose and confirm the exact SKU.');
      return;
    }
    if (this.form.invalid || this.problem()) {
      this.error.set(this.problem() ?? 'Check the price (up to 2 decimals), quantities and reason.');
      return;
    }
    const v = this.form.getRawValue();
    const input = {
      productSkuId: this.sku()?.productSkuId,
      sellingPrice: Number(v.sellingPrice),
      minQuantity: v.minQuantity ? Number(v.minQuantity) : null,
      maxQuantity: v.maxQuantity ? Number(v.maxQuantity) : null,
      effectiveFrom: v.effectiveFrom || null,
      effectiveTo: v.effectiveTo || null,
      reason: v.reason.trim(),
    };
    const rule = this.rule();
    this.saving.set(true);
    (rule ? this.service.updateCustomerPrice(rule.customerSkuPriceId, input) : this.service.createCustomerPrice(this.customerId(), input)).subscribe({
      next: (saved) => {
        this.saving.set(false);
        this.saved.emit(saved);
      },
      error: (e) => {
        this.saving.set(false);
        this.error.set(problemDetail(e));
        if (e?.error?.code === 'rule_conflict') this.conflicts.set(e.error.details ?? []);
      },
    });
  }
}
