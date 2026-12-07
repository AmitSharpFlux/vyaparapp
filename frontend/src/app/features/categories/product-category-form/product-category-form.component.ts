import { Component, computed, inject, input, OnInit, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { catchError, concatMap, map, Observable, of } from 'rxjs';
import { ImagePickerComponent } from '../../../shared/image-picker/image-picker.component';
import { applyServerErrors, errorMessage, problemDetail } from '../../../shared/validation/form-validators';
import { categoryOptions, ProductCategory, ProductCategoryTreeNode, subtreeIds } from '../product-category.models';
import { ProductCategoryService } from '../product-category.service';

const CODE_PATTERN = /^[A-Za-z0-9][A-Za-z0-9_-]{0,39}$/;

/** Add or edit a category, including its parent (moving the whole subtree) and image. */
@Component({
  selector: 'app-product-category-form',
  imports: [ReactiveFormsModule, RouterLink, ImagePickerComponent],
  templateUrl: './product-category-form.component.html',
})
export class ProductCategoryFormComponent implements OnInit {
  /** Route parameter when editing. */
  readonly categoryId = input<string>();
  /** Query parameter: preselected parent when adding a subcategory. */
  readonly parentId = input<string>();

  private readonly categories = inject(ProductCategoryService);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly isEdit = computed(() => !!this.categoryId());
  protected readonly category = signal<ProductCategory | null>(null);
  protected readonly loading = signal(false);
  protected readonly loadError = signal<string | null>(null);
  protected readonly saving = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly image = signal<File | null>(null);

  private readonly all = toSignal(this.categories.list().pipe(catchError(() => of([] as ProductCategory[]))), { initialValue: [] as ProductCategory[] });
  private readonly tree = toSignal(this.categories.tree(true).pipe(catchError(() => of([] as ProductCategoryTreeNode[]))), { initialValue: [] as ProductCategoryTreeNode[] });

  /** Parent choices: never the category itself or anything below it; inactive ones only if already the parent. */
  protected readonly parentOptions = computed(() => {
    const id = this.categoryId();
    const excluded = id ? subtreeIds(this.tree(), id) : new Set<string>();
    const currentParent = this.category()?.parentCategoryId;
    return categoryOptions(this.all()).filter((o) => !excluded.has(o.id) && (o.isActive || o.id === currentParent));
  });

  protected readonly form = this.fb.group({
    categoryName: ['', [Validators.required, Validators.maxLength(150)]],
    categoryCode: ['', [Validators.maxLength(40), Validators.pattern(CODE_PATTERN)]],
    parentCategoryId: [''],
    description: ['', Validators.maxLength(1000)],
    displayOrder: [0, [Validators.min(0), Validators.max(9999)]],
  });

  ngOnInit(): void {
    const id = this.categoryId();
    if (!id) {
      if (this.parentId()) this.form.controls.parentCategoryId.setValue(this.parentId()!);
      return;
    }
    this.form.controls.categoryCode.addValidators(Validators.required);
    this.loading.set(true);
    this.categories.get(id).subscribe({
      next: (c) => {
        this.category.set(c);
        this.form.patchValue({ categoryName: c.categoryName, categoryCode: c.categoryCode, parentCategoryId: c.parentCategoryId ?? '', description: c.description ?? '', displayOrder: c.displayOrder });
        this.loading.set(false);
      },
      error: (error) => {
        this.loading.set(false);
        this.loadError.set(error?.status === 404 ? 'This category does not exist.' : 'The category could not be loaded.');
      },
    });
  }

  protected error(path: string, label: string): string | null {
    const control = this.form.get(path);
    if (control?.hasError('pattern') && (control.touched || control.dirty)) return 'Use letters, digits, - or _ (no spaces).';
    return errorMessage(control, label);
  }

  protected removeImage(): void {
    const c = this.category();
    if (!c || !confirm('Remove the category image?')) return;
    this.categories.removeImage(c.productCategoryId).subscribe({
      next: (updated) => this.category.set(updated),
      error: (error) => this.formError.set(problemDetail(error)),
    });
  }

  protected submit(): void {
    this.formError.set(null);
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const v = this.form.getRawValue();
    const input = {
      categoryName: v.categoryName.trim(),
      categoryCode: v.categoryCode.trim().toUpperCase() || null,
      parentCategoryId: v.parentCategoryId || null,
      description: v.description.trim() || null,
      displayOrder: Number(v.displayOrder) || 0,
    };
    const id = this.categoryId();
    const save: Observable<ProductCategory> = id ? this.categories.update(id, input) : this.categories.create(input);
    this.saving.set(true);
    save
      .pipe(
        // The image goes up once the category exists; a failed upload keeps the saved category.
        concatMap((saved) => {
          const file = this.image();
          if (!file) return of({ saved, imageError: null as string | null });
          return this.categories.uploadImage(saved.productCategoryId, file).pipe(
            map((withImage) => ({ saved: withImage, imageError: null as string | null })),
            catchError((error) => of({ saved, imageError: problemDetail(error, 'The image could not be uploaded.') as string | null })),
          );
        }),
      )
      .subscribe({
        next: ({ saved, imageError }) => {
          this.saving.set(false);
          if (imageError) {
            this.formError.set(`Category saved, but ${imageError.charAt(0).toLowerCase()}${imageError.slice(1)}`);
            this.router.navigate(['/categories', saved.productCategoryId, 'edit']);
            return;
          }
          this.router.navigate(['/categories/tree']);
        },
        error: (error) => {
          this.saving.set(false);
          this.formError.set(applyServerErrors(this.form, error));
        },
      });
  }
}
