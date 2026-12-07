import { Component, computed, inject, input, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { forkJoin, of } from 'rxjs';
import { applyServerErrors, errorMessage, problemDetail } from '../../../shared/validation/form-validators';
import { formatQuantity, PackagingOption, ProductSku, ProductVariant, quantityProblems } from '../product-sku.models';
import { ProductSkuService } from '../product-sku.service';
import { ProductVariantService } from '../product-variant.service';

const QUANTITY = /^\d+(\.\d{1,4})?$/;

/** Add an SKU (variant + packaging) or edit its code, barcode and order limits. Duplicates are shown, never overwritten. */
@Component({
  selector: 'app-product-sku-form',
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './product-sku-form.component.html',
})
export class ProductSkuFormComponent implements OnInit {
  readonly productId = input.required<string>();
  readonly skuId = input<string>();

  private readonly service = inject(ProductSkuService);
  private readonly variantService = inject(ProductVariantService);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly format = formatQuantity;
  protected readonly isEdit = computed(() => !!this.skuId());
  protected readonly variants = signal<ProductVariant[]>([]);
  protected readonly packaging = signal<PackagingOption[]>([]);
  protected readonly sku = signal<ProductSku | null>(null);
  protected readonly loading = signal(true);
  protected readonly loadError = signal<string | null>(null);
  protected readonly saving = signal(false);
  protected readonly formError = signal<string | null>(null);

  protected readonly form = this.fb.group({
    productVariantId: [''],
    productPackagingOptionId: ['', Validators.required],
    skuCode: ['', [Validators.maxLength(60), Validators.pattern(/^[A-Za-z0-9][A-Za-z0-9._/-]{0,59}$/)]],
    barcode: ['', Validators.pattern(/^[0-9A-Za-z-]{4,48}$/)],
    minOrderQuantity: ['', Validators.pattern(QUANTITY)],
    maxOrderQuantity: ['', Validators.pattern(QUANTITY)],
  });

  private readonly selection = signal({ variantId: '', packagingId: '' });
  protected readonly activeVariants = computed(() => this.variants().filter((v) => v.isActive));
  /** Packaging options for the chosen variant: shared ones plus the variant's own. */
  protected readonly packagingChoices = computed(() => {
    const variantId = this.selection().variantId;
    return this.packaging().filter((o) => o.isActive && (!o.productVariantId || o.productVariantId === variantId));
  });
  protected readonly chosenPackaging = computed(() => this.sku() ? this.packaging().find((o) => o.productPackagingOptionId === this.sku()!.productPackagingOptionId) : this.packaging().find((o) => o.productPackagingOptionId === this.selection().packagingId));

  ngOnInit(): void {
    const id = this.skuId();
    forkJoin({
      variants: this.variantService.list(this.productId()),
      packaging: this.service.packaging(this.productId()),
      sku: id ? this.service.get(id) : of(null),
    }).subscribe({
      next: ({ variants, packaging, sku }) => {
        this.variants.set(variants);
        this.packaging.set(packaging);
        if (sku) {
          this.sku.set(sku);
          this.form.patchValue({
            productVariantId: sku.variant?.productVariantId ?? '',
            productPackagingOptionId: sku.productPackagingOptionId,
            skuCode: sku.skuCode,
            barcode: sku.barcode ?? '',
            minOrderQuantity: formatQuantity(sku.minOrderQuantity),
            maxOrderQuantity: formatQuantity(sku.maxOrderQuantity),
          });
          this.form.controls.skuCode.addValidators(Validators.required);
          this.form.controls.productVariantId.disable();
          this.form.controls.productPackagingOptionId.disable();
        } else if (variants.some((v) => v.isActive)) {
          this.form.controls.productVariantId.addValidators(Validators.required);
        }
        this.loading.set(false);
      },
      error: () => {
        this.loading.set(false);
        this.loadError.set('The product or SKU could not be loaded.');
      },
    });
    this.form.valueChanges.subscribe(() => {
      const v = this.form.getRawValue();
      this.selection.set({ variantId: v.productVariantId, packagingId: v.productPackagingOptionId });
    });
  }

  protected error(path: string, label: string): string | null {
    const control = this.form.get(path);
    if (control?.hasError('pattern') && (control.touched || control.dirty)) {
      return path === 'barcode' ? 'Use 4–48 letters, digits or - (no spaces).' : path === 'skuCode' ? 'Use letters, digits, . _ / or - (no spaces).' : 'Enter a positive number with up to 4 decimal places.';
    }
    return errorMessage(control, label);
  }

  /** Instant feedback on order limits using the packaging's quantity rules. */
  protected limitProblem(field: 'minOrderQuantity' | 'maxOrderQuantity'): string | null {
    const option = this.chosenPackaging();
    const raw = this.form.controls[field].value;
    if (!option || !raw || !QUANTITY.test(raw)) return null;
    const rules = {
      isLoose: option.packagingType === 'loose',
      allowsDecimalQuantity: option.allowsDecimalQuantity,
      quantityStep: option.quantityStep ?? 1,
      minOrderQuantity: 0,
      maxOrderQuantity: null,
      sellingUnit: option.sellingUnit,
      packagingName: option.packagingName,
    };
    return quantityProblems(rules, Number(raw))[0] ?? null;
  }

  protected generate(): void {
    const v = this.form.getRawValue();
    if (!v.productPackagingOptionId) {
      this.formError.set('Choose the packaging first.');
      return;
    }
    this.service.generateCode(this.productId(), v.productVariantId || null, v.productPackagingOptionId).subscribe({
      next: (result) => this.form.controls.skuCode.setValue(result.skuCode),
      error: (error) => this.formError.set(problemDetail(error)),
    });
  }

  protected submit(): void {
    this.formError.set(null);
    this.form.markAllAsTouched();
    if (this.form.invalid || this.limitProblem('minOrderQuantity') || this.limitProblem('maxOrderQuantity')) return;
    const v = this.form.getRawValue();
    const min = v.minOrderQuantity ? Number(v.minOrderQuantity) : null;
    const max = v.maxOrderQuantity ? Number(v.maxOrderQuantity) : null;
    const id = this.skuId();
    const request = id
      ? this.service.update(id, { skuCode: v.skuCode.trim().toUpperCase(), barcode: v.barcode.trim() || null, minOrderQuantity: min ?? this.sku()!.minOrderQuantity, maxOrderQuantity: max })
      : this.service.create(this.productId(), {
          productVariantId: v.productVariantId || null,
          productPackagingOptionId: v.productPackagingOptionId,
          skuCode: v.skuCode.trim().toUpperCase() || null,
          barcode: v.barcode.trim() || null,
          minOrderQuantity: min,
          maxOrderQuantity: max,
        });
    this.saving.set(true);
    request.subscribe({
      next: () => {
        this.saving.set(false);
        this.router.navigate(['/products', this.productId()], { fragment: 'skus' });
      },
      error: (error) => {
        this.saving.set(false);
        this.formError.set(applyServerErrors(this.form, error));
      },
    });
  }
}
