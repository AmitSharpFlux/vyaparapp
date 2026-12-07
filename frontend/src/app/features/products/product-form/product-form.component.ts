import { Component, computed, inject, input, OnInit, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { catchError, concatMap, map, of } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { ImagePickerComponent } from '../../../shared/image-picker/image-picker.component';
import { applyServerErrors, errorMessage, problemDetail } from '../../../shared/validation/form-validators';
import { categoryOptions, CataloguePermissions, ProductCategory } from '../../categories/product-category.models';
import { ProductCategoryService } from '../../categories/product-category.service';
import { MAX_IMAGE_BYTES, Product, ProductInput } from '../product.models';
import { ProductService } from '../product.service';
import { MeasurementUnit, UNIT_CATEGORIES } from '../product-sku.models';
import { UnitService } from '../unit.service';

const CODE_PATTERN = /^[A-Za-z0-9][A-Za-z0-9._/-]{0,39}$/;
const BARCODE_PATTERN = /^[0-9A-Za-z-]{4,48}$/;

/** Add or edit a product. The image (optional) is uploaded after the product is saved. */
@Component({
  selector: 'app-product-form',
  imports: [ReactiveFormsModule, RouterLink, ImagePickerComponent],
  templateUrl: './product-form.component.html',
})
export class ProductFormComponent implements OnInit {
  readonly productId = input<string>();
  /** Query parameter: preselected category. */
  readonly categoryId = input<string>();

  private readonly products = inject(ProductService);
  private readonly auth = inject(AuthenticationService);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly maxImageBytes = MAX_IMAGE_BYTES;
  protected readonly canManageImages = computed(() => this.auth.hasPermission(CataloguePermissions.manageImages));
  protected readonly isEdit = computed(() => !!this.productId());
  protected readonly product = signal<Product | null>(null);
  protected readonly loading = signal(false);
  protected readonly loadError = signal<string | null>(null);
  protected readonly saving = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly image = signal<File | null>(null);

  private readonly categories = toSignal(inject(ProductCategoryService).list().pipe(catchError(() => of([] as ProductCategory[]))), { initialValue: null });
  /** Active categories, plus the product's current one even if it has been deactivated. */
  protected readonly categoryChoices = computed(() => {
    const current = this.product()?.category.productCategoryId;
    return categoryOptions(this.categories() ?? []).filter((o) => o.isActive || o.id === current);
  });
  protected readonly unitGroups = UNIT_CATEGORIES;
  private readonly units = toSignal(inject(UnitService).list(true).pipe(catchError(() => of([] as MeasurementUnit[]))), { initialValue: [] as MeasurementUnit[] });
  /** Active units grouped by category, plus the product's current base unit even if it has been deactivated. */
  protected unitsIn(category: string): MeasurementUnit[] {
    const current = this.product()?.baseUnit?.measurementUnitId;
    return this.units().filter((u) => u.unitCategory === category && (u.isActive || u.measurementUnitId === current));
  }

  protected readonly noCategories = computed(() => this.categories() !== null && this.categoryChoices().length === 0);

  protected readonly form = this.fb.group({
    productName: ['', [Validators.required, Validators.maxLength(200)]],
    productCode: ['', [Validators.maxLength(40), Validators.pattern(CODE_PATTERN)]],
    productCategoryId: ['', Validators.required],
    baseUnitId: [''],
    brand: ['', Validators.maxLength(100)],
    barcode: ['', Validators.pattern(BARCODE_PATTERN)],
    description: ['', Validators.maxLength(2000)],
  });

  ngOnInit(): void {
    const id = this.productId();
    if (!id) {
      if (this.categoryId()) this.form.controls.productCategoryId.setValue(this.categoryId()!);
      return;
    }
    this.form.controls.productCode.addValidators(Validators.required);
    this.loading.set(true);
    this.products.get(id).subscribe({
      next: (p) => {
        this.product.set(p);
        this.form.patchValue({ productName: p.productName, productCode: p.productCode, productCategoryId: p.category.productCategoryId, baseUnitId: p.baseUnit?.measurementUnitId ?? '', brand: p.brand ?? '', barcode: p.barcode ?? '', description: p.description ?? '' });
        this.loading.set(false);
      },
      error: (error) => {
        this.loading.set(false);
        this.loadError.set(error?.status === 404 ? 'This product does not exist.' : 'The product could not be loaded.');
      },
    });
  }

  protected error(path: string, label: string): string | null {
    const control = this.form.get(path);
    if (control?.hasError('pattern') && (control.touched || control.dirty)) {
      return path === 'barcode' ? 'Use 4–48 letters, digits or - (no spaces).' : 'Use letters, digits, . _ / or - (no spaces).';
    }
    return errorMessage(control, label);
  }

  protected submit(): void {
    this.formError.set(null);
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const v = this.form.getRawValue();
    const input: ProductInput = {
      productName: v.productName.trim(),
      productCode: v.productCode.trim().toUpperCase() || null,
      productCategoryId: v.productCategoryId,
      baseUnitId: v.baseUnitId || null,
      brand: v.brand.trim() || null,
      barcode: v.barcode.trim() || null,
      description: v.description.trim() || null,
    };
    const id = this.productId();
    this.saving.set(true);
    (id ? this.products.update(id, input) : this.products.create(input))
      .pipe(
        concatMap((saved) => {
          const file = this.image();
          if (!file) return of({ saved, imageError: null as string | null });
          return this.products.uploadImage(saved.productId, file).pipe(
            map((withImage) => ({ saved: withImage, imageError: null as string | null })),
            catchError((error) => of({ saved, imageError: problemDetail(error, 'The image could not be uploaded.') as string | null })),
          );
        }),
      )
      .subscribe({
        next: ({ saved, imageError }) => {
          this.saving.set(false);
          this.router.navigate(['/products', saved.productId], imageError ? { state: { notice: `Product saved, but the image was not: ${imageError}` } } : {});
        },
        error: (error) => {
          this.saving.set(false);
          this.formError.set(applyServerErrors(this.form, error));
        },
      });
  }
}
