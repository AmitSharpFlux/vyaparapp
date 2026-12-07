import { Component, computed, inject, input, OnInit, signal } from '@angular/core';
import { FormBuilder, FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { forkJoin, of } from 'rxjs';
import { applyServerErrors, errorMessage } from '../../../shared/validation/form-validators';
import { ProductVariant, VariantAttributeDefinition, VariantInput } from '../product-sku.models';
import { ProductVariantService } from '../product-variant.service';

/**
 * Add or edit a variant. Attribute fields are built from the product's open attributes (assigned without a
 * product-level value), so each product shows only the characteristics that distinguish its variants.
 */
@Component({
  selector: 'app-product-variant-form',
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './product-variant-form.component.html',
})
export class ProductVariantFormComponent implements OnInit {
  readonly productId = input.required<string>();
  readonly variantId = input<string>();

  private readonly service = inject(ProductVariantService);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly isEdit = computed(() => !!this.variantId());
  protected readonly definitions = signal<VariantAttributeDefinition[]>([]);
  protected readonly variant = signal<ProductVariant | null>(null);
  protected readonly loading = signal(true);
  protected readonly loadError = signal<string | null>(null);
  protected readonly saving = signal(false);
  protected readonly formError = signal<string | null>(null);

  protected readonly form = this.fb.group({
    variantName: ['', [Validators.required, Validators.maxLength(150)]],
    variantCode: ['', [Validators.maxLength(20), Validators.pattern(/^[A-Za-z0-9][A-Za-z0-9-]{0,19}$/)]],
    description: ['', Validators.maxLength(1000)],
    displayOrder: [0, [Validators.min(0), Validators.max(9999)]],
  });
  /** One control per open attribute, keyed by attribute id: a value id (list) or text. */
  protected readonly attributeControls = new FormGroup<Record<string, FormControl<string>>>({});

  ngOnInit(): void {
    const id = this.variantId();
    forkJoin({ definitions: this.service.attributes(this.productId()), variant: id ? this.service.get(id) : of(null) }).subscribe({
      next: ({ definitions, variant }) => {
        this.definitions.set(definitions);
        for (const d of definitions) {
          const current = variant?.attributes.find((a) => a.productAttributeId === d.productAttributeId);
          const value = d.dataType === 'list' ? (current?.productAttributeValueId ?? '') : (current?.value ?? '');
          this.attributeControls.addControl(d.productAttributeId, new FormControl(value, { nonNullable: true, validators: Validators.maxLength(200) }));
        }
        if (variant) {
          this.variant.set(variant);
          this.form.patchValue({ variantName: variant.variantName, variantCode: variant.variantCode, description: variant.description ?? '', displayOrder: variant.displayOrder });
          this.form.controls.variantCode.addValidators(Validators.required);
        }
        this.loading.set(false);
      },
      error: (error) => {
        this.loading.set(false);
        this.loadError.set(error?.status === 404 ? 'This product or variant does not exist.' : 'The variant could not be loaded.');
      },
    });
  }

  protected error(path: string, label: string): string | null {
    const control = this.form.get(path);
    if (control?.hasError('pattern') && (control.touched || control.dirty)) return 'Use letters, digits or - (no spaces).';
    return errorMessage(control, label);
  }

  protected activeValues(d: VariantAttributeDefinition) {
    const current = this.attributeControls.controls[d.productAttributeId]?.value;
    return d.values.filter((v) => v.isActive || v.productAttributeValueId === current);
  }

  protected submit(): void {
    this.formError.set(null);
    if (this.form.invalid || this.attributeControls.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const v = this.form.getRawValue();
    const attributes = this.definitions()
      .map((d) => ({ d, value: this.attributeControls.controls[d.productAttributeId].value.trim() }))
      .filter((x) => x.value)
      .map(({ d, value }) => ({
        productAttributeId: d.productAttributeId,
        productAttributeValueId: d.dataType === 'list' ? value : null,
        textValue: d.dataType === 'text' ? value : null,
      }));
    const input: VariantInput = {
      variantName: v.variantName.trim(),
      variantCode: v.variantCode.trim().toUpperCase() || null,
      description: v.description.trim() || null,
      displayOrder: Number(v.displayOrder) || 0,
      attributes,
    };
    const id = this.variantId();
    this.saving.set(true);
    (id ? this.service.update(id, input) : this.service.create(this.productId(), input)).subscribe({
      next: () => {
        this.saving.set(false);
        this.router.navigate(['/products', this.productId()], { fragment: 'variants' });
      },
      error: (error) => {
        this.saving.set(false);
        this.formError.set(applyServerErrors(this.form, error));
        const errors = error?.error?.errors as Record<string, string[]> | undefined;
        const attributeMessages = Object.entries(errors ?? {}).filter(([k]) => k.startsWith('Attributes')).flatMap(([, m]) => m);
        if (attributeMessages.length) this.formError.set(attributeMessages.join(' '));
      },
    });
  }
}
