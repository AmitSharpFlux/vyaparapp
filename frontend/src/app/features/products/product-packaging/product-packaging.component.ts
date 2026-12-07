import { Component, computed, inject, input, OnInit, output, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { applyServerErrors, problemDetail } from '../../../shared/validation/form-validators';
import { Product } from '../product.models';
import { formatQuantity, MeasurementUnit, PackagingInput, PackagingOption, ProductVariant } from '../product-sku.models';
import { ProductSkuService } from '../product-sku.service';
import { UnitService } from '../unit.service';

/** Positive number with at most 4 decimals (the database precision). */
const QUANTITY = /^\d+(\.\d{1,4})?$/;

/**
 * Packaging options of a product: loose sale by a measurable unit, or fixed packs holding a quantity of a unit
 * (25 kg bag) or of another pack (box of 12 bottles). Pricing is separate.
 */
@Component({
  selector: 'app-product-packaging',
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './product-packaging.component.html',
})
export class ProductPackagingComponent implements OnInit {
  readonly product = input.required<Product>();
  readonly variants = input<ProductVariant[]>([]);
  readonly canManage = input(false);
  readonly changed = output<void>();

  private readonly skus = inject(ProductSkuService);
  private readonly unitService = inject(UnitService);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly format = formatQuantity;
  protected readonly options = signal<PackagingOption[] | null>(null);
  protected readonly units = signal<MeasurementUnit[]>([]);
  protected readonly editing = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly message = signal<{ text: string; error: boolean } | null>(null);
  protected readonly formError = signal<string | null>(null);

  protected readonly form = this.fb.group({
    packagingType: ['fixed' as 'fixed' | 'loose'],
    packagingName: ['', Validators.maxLength(100)],
    productVariantId: [''],
    sellingUnitId: ['', Validators.required],
    packQuantity: ['', Validators.pattern(QUANTITY)],
    contents: ['unit' as 'unit' | 'inner'],
    packUnitId: [''],
    innerPackagingOptionId: [''],
    quantityStep: ['', Validators.pattern(QUANTITY)],
    displayOrder: [0],
  });

  private readonly baseCategory = computed(() => this.product().baseUnit?.unitCategory ?? null);
  /** Units measured like the base unit (only these can be converted into it). */
  protected readonly measurableUnits = computed(() => this.units().filter((u) => u.isActive && u.unitCategory === this.baseCategory()));
  protected readonly sellingUnits = computed(() => this.units().filter((u) => u.isActive));
  protected readonly innerOptions = computed(() => (this.options() ?? []).filter((o) => o.packagingType === 'fixed' && o.isActive && o.productPackagingOptionId !== this.editing()));

  ngOnInit(): void {
    this.load();
    this.unitService.list(true).subscribe({ next: (units) => this.units.set(units) });
  }

  load(): void {
    this.skus.packaging(this.product().productId).subscribe({ next: (list) => this.options.set(list), error: () => this.options.set([]) });
  }

  protected variantName(id: string | null): string {
    return id ? (this.variants().find((v) => v.productVariantId === id)?.variantName ?? 'One variant') : 'All variants';
  }

  protected startAdd(type: 'fixed' | 'loose'): void {
    const base = this.product().baseUnit?.measurementUnitId ?? '';
    this.form.reset({ packagingType: type, contents: 'unit', sellingUnitId: type === 'loose' ? base : '', packUnitId: base, displayOrder: 0 });
    this.formError.set(null);
    this.editing.set('new');
  }

  protected startEdit(o: PackagingOption): void {
    this.form.reset({
      packagingType: o.packagingType,
      packagingName: o.packagingName,
      productVariantId: o.productVariantId ?? '',
      sellingUnitId: o.sellingUnit.measurementUnitId,
      packQuantity: o.packQuantity === null ? '' : formatQuantity(o.packQuantity),
      contents: o.innerPackagingOptionId ? 'inner' : 'unit',
      packUnitId: o.packUnit?.measurementUnitId ?? '',
      innerPackagingOptionId: o.innerPackagingOptionId ?? '',
      quantityStep: o.quantityStep === null ? '' : formatQuantity(o.quantityStep),
      displayOrder: o.displayOrder,
    });
    this.formError.set(null);
    this.editing.set(o.productPackagingOptionId);
  }

  protected save(): void {
    const v = this.form.getRawValue();
    this.form.markAllAsTouched();
    if (this.form.invalid) {
      this.formError.set('Check the highlighted values. Quantities are numbers with up to 4 decimal places.');
      return;
    }
    const fixed = v.packagingType === 'fixed';
    const input: PackagingInput = {
      packagingType: v.packagingType,
      packagingName: v.packagingName.trim() || null,
      productVariantId: v.productVariantId || null,
      sellingUnitId: v.sellingUnitId,
      packQuantity: fixed && v.packQuantity ? Number(v.packQuantity) : null,
      packUnitId: fixed && v.contents === 'unit' ? v.packUnitId || null : null,
      innerPackagingOptionId: fixed && v.contents === 'inner' ? v.innerPackagingOptionId || null : null,
      quantityStep: !fixed && v.quantityStep ? Number(v.quantityStep) : null,
      displayOrder: Number(v.displayOrder) || 0,
    };
    const editing = this.editing();
    this.busy.set(true);
    (editing === 'new' ? this.skus.createPackaging(this.product().productId, input) : this.skus.updatePackaging(editing!, input)).subscribe({
      next: (saved) => {
        this.busy.set(false);
        this.editing.set(null);
        this.message.set({ text: `Saved "${saved.packagingName}": ${saved.description}.`, error: false });
        this.load();
        this.changed.emit();
      },
      error: (error) => {
        this.busy.set(false);
        const text = applyServerErrors(this.form, error);
        const errors = error?.error?.errors as Record<string, string[]> | undefined;
        this.formError.set(errors ? Object.values(errors).flat().join(' ') : error?.status === 409 ? problemDetail(error) : text);
      },
    });
  }

  protected toggle(o: PackagingOption): void {
    this.run(this.skus.setPackagingActivation(o.productPackagingOptionId, !o.isActive), o.isActive ? `"${o.packagingName}" deactivated; its SKUs are no longer offered.` : `"${o.packagingName}" activated.`);
  }

  protected remove(o: PackagingOption): void {
    if (!confirm(`Delete "${o.packagingName}"?`)) return;
    this.run(this.skus.deletePackaging(o.productPackagingOptionId), `"${o.packagingName}" deleted.`);
  }

  private run(request: Observable<unknown>, done: string): void {
    this.busy.set(true);
    request.subscribe({
      next: () => {
        this.busy.set(false);
        this.message.set({ text: done, error: false });
        this.load();
        this.changed.emit();
      },
      error: (error) => {
        this.busy.set(false);
        this.message.set({ text: problemDetail(error), error: true });
      },
    });
  }
}
