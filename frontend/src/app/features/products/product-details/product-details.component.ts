import { DatePipe } from '@angular/common';
import { Component, computed, inject, input, OnInit, signal, viewChild } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { ImagePickerComponent } from '../../../shared/image-picker/image-picker.component';
import { problemDetail } from '../../../shared/validation/form-validators';
import { CataloguePermissions } from '../../categories/product-category.models';
import { ProductAttributeService } from '../product-attribute.service';
import { AssignmentInput, MAX_IMAGE_BYTES, Product, ProductAttribute } from '../product.models';
import { ProductService } from '../product.service';
import { PackagingOption, ProductVariant, SkuPermissions } from '../product-sku.models';
import { ProductSkuService } from '../product-sku.service';
import { ProductVariantService } from '../product-variant.service';
import { ProductPackagingComponent } from '../product-packaging/product-packaging.component';
import { ProductSkuListComponent } from '../product-sku-list/product-sku-list.component';
import { ProductVariantListComponent } from '../product-variant-list/product-variant-list.component';

interface AssignmentRow {
  productAttributeId: string;
  productAttributeValueId: string;
  textValue: string;
}

/** Product profile with image management and the product's attributes. */
@Component({
  selector: 'app-product-details',
  imports: [RouterLink, DatePipe, ImagePickerComponent, ProductVariantListComponent, ProductPackagingComponent, ProductSkuListComponent],
  templateUrl: './product-details.component.html',
})
export class ProductDetailsComponent implements OnInit {
  readonly productId = input.required<string>();

  private readonly products = inject(ProductService);
  private readonly attributeService = inject(ProductAttributeService);
  private readonly auth = inject(AuthenticationService);
  private readonly picker = viewChild(ImagePickerComponent);
  private readonly skuList = viewChild(ProductSkuListComponent);
  private readonly variantService = inject(ProductVariantService);
  private readonly skuService = inject(ProductSkuService);

  protected readonly skuPermissions = SkuPermissions;
  /** Variants and packaging feed the SKU section (which combinations exist). */
  protected readonly variantList = signal<ProductVariant[]>([]);
  protected readonly packagingList = signal<PackagingOption[]>([]);

  protected readonly permissions = CataloguePermissions;
  protected readonly can = (code: string) => this.auth.hasPermission(code);
  protected readonly maxImageBytes = MAX_IMAGE_BYTES;
  protected readonly product = signal<Product | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly message = signal<{ text: string; error: boolean } | null>(null);
  protected readonly pendingImage = signal<File | null>(null);

  protected readonly attributes = signal<ProductAttribute[]>([]);
  protected readonly editingAttributes = signal(false);
  protected readonly rows = signal<AssignmentRow[]>([]);
  protected readonly attributeErrors = signal<string[]>([]);
  private readonly byId = computed(() => new Map(this.attributes().map((a) => [a.productAttributeId, a])));

  constructor() {
    const notice = inject(Router).getCurrentNavigation()?.extras.state?.['notice'] as string | undefined;
    if (notice) this.message.set({ text: notice, error: true });
  }

  ngOnInit(): void {
    this.products.get(this.productId()).subscribe({
      next: (p) => {
        this.product.set(p);
        this.reloadCatalogue();
      },
      error: (error) => this.loadError.set(error?.status === 404 ? 'This product does not exist.' : 'The product could not be loaded.'),
    });
  }

  /** Reloads variants and packaging after either changes, then the SKUs that depend on them. */
  protected reloadCatalogue(): void {
    const id = this.productId();
    if (this.can(SkuPermissions.viewVariants)) this.variantService.list(id).subscribe({ next: (v) => this.variantList.set(v) });
    if (this.can(SkuPermissions.viewSkus)) this.skuService.packaging(id).subscribe({ next: (p) => this.packagingList.set(p) });
    this.skuList()?.load();
  }

  protected attribute(id: string): ProductAttribute | undefined {
    return this.byId().get(id);
  }

  /** Attributes that can be added to a row: active ones, plus any already assigned (even if inactive). */
  protected choices(row: AssignmentRow): ProductAttribute[] {
    const used = new Set(this.rows().map((r) => r.productAttributeId));
    const assigned = new Set(this.product()?.attributes.map((a) => a.productAttributeId));
    return this.attributes().filter((a) => a.productAttributeId === row.productAttributeId || (!used.has(a.productAttributeId) && (a.isActive || assigned.has(a.productAttributeId))));
  }

  protected toggleActive(): void {
    const p = this.product()!;
    if (p.isActive && !confirm(`Deactivate ${p.productName}? It stays on record but is hidden from the default list.`)) return;
    this.run(this.products.setActivation(p.productId, !p.isActive), p.isActive ? 'Product deactivated.' : 'Product reactivated.');
  }

  protected uploadImage(): void {
    const file = this.pendingImage();
    if (!file) return;
    this.run(this.products.uploadImage(this.product()!.productId, file), 'Image saved.', () => this.picker()?.clear());
  }

  protected removeImage(): void {
    if (!confirm('Remove the product image?')) return;
    this.run(this.products.removeImage(this.product()!.productId), 'Image removed.');
  }

  protected editAttributes(): void {
    this.attributeErrors.set([]);
    this.attributeService.list(true).subscribe({
      next: (list) => {
        this.attributes.set(list);
        this.rows.set(
          this.product()!.attributes.map((a) => ({
            productAttributeId: a.productAttributeId,
            productAttributeValueId: a.dataType === 'list' ? (a.productAttributeValueId ?? '') : '',
            textValue: a.dataType === 'text' ? (a.value ?? '') : '',
          })),
        );
        this.editingAttributes.set(true);
      },
      error: (error) => this.message.set({ text: problemDetail(error, 'Attributes could not be loaded.'), error: true }),
    });
  }

  protected addRow(): void {
    this.rows.update((rows) => [...rows, { productAttributeId: '', productAttributeValueId: '', textValue: '' }]);
  }

  protected updateRow(index: number, change: Partial<AssignmentRow>): void {
    this.rows.update((rows) => rows.map((row, i) => (i === index ? { ...row, ...change, ...(change.productAttributeId !== undefined ? { productAttributeValueId: '', textValue: '' } : {}) } : row)));
  }

  protected removeRow(index: number): void {
    this.rows.update((rows) => rows.filter((_, i) => i !== index));
  }

  protected saveAttributes(): void {
    const rows = this.rows().filter((r) => r.productAttributeId);
    const input: AssignmentInput[] = rows.map((r) => ({
      productAttributeId: r.productAttributeId,
      productAttributeValueId: r.productAttributeValueId || null,
      textValue: r.textValue.trim() || null,
    }));
    this.busy.set(true);
    this.attributeErrors.set([]);
    this.products.setAttributes(this.product()!.productId, input).subscribe({
      next: (assigned) => {
        this.busy.set(false);
        this.product.update((p) => (p ? { ...p, attributes: assigned } : p));
        this.editingAttributes.set(false);
        this.message.set({ text: 'Attributes saved.', error: false });
      },
      error: (error) => {
        this.busy.set(false);
        const errors = error?.error?.errors as Record<string, string[]> | undefined;
        this.attributeErrors.set(errors ? Object.values(errors).flat() : [problemDetail(error)]);
      },
    });
  }

  private run(request: ReturnType<ProductService['get']>, done: string, after?: () => void): void {
    this.busy.set(true);
    this.message.set(null);
    request.subscribe({
      next: (p) => {
        this.product.set(p);
        this.busy.set(false);
        this.message.set({ text: done, error: false });
        after?.();
      },
      error: (error) => {
        this.busy.set(false);
        this.message.set({ text: problemDetail(error), error: true });
      },
    });
  }
}
