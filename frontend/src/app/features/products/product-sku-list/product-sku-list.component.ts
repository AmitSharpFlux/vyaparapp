import { Component, computed, inject, input, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { problemDetail } from '../../../shared/validation/form-validators';
import { formatQuantity, PackagingOption, ProductSku, ProductVariant } from '../product-sku.models';
import { ProductSkuService } from '../product-sku.service';

/** SKUs of one product, with a shortcut to create every missing variant × packaging combination at once. */
@Component({
  selector: 'app-product-sku-list',
  imports: [RouterLink],
  templateUrl: './product-sku-list.component.html',
})
export class ProductSkuListComponent implements OnInit {
  readonly productId = input.required<string>();
  readonly variants = input<ProductVariant[]>([]);
  readonly packaging = input<PackagingOption[]>([]);
  readonly canManage = input(false);

  private readonly service = inject(ProductSkuService);
  protected readonly format = formatQuantity;
  protected readonly skus = signal<ProductSku[] | null>(null);
  protected readonly busy = signal(false);
  protected readonly message = signal<{ text: string; error: boolean; details?: string[] } | null>(null);

  /** Active variant × applicable active packaging combinations that have no SKU yet. */
  protected readonly missing = computed(() => {
    const existing = new Set((this.skus() ?? []).map((s) => `${s.variant?.productVariantId ?? ''}|${s.productPackagingOptionId}`));
    const variants = this.variants().filter((v) => v.isActive);
    const scopes: (ProductVariant | null)[] = variants.length ? variants : [null];
    const combos: { variant: ProductVariant | null; option: PackagingOption }[] = [];
    for (const variant of scopes) {
      for (const option of this.packaging().filter((o) => o.isActive)) {
        if (option.productVariantId && option.productVariantId !== variant?.productVariantId) continue;
        if (!existing.has(`${variant?.productVariantId ?? ''}|${option.productPackagingOptionId}`)) combos.push({ variant, option });
      }
    }
    return combos;
  });

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.service.listForProduct(this.productId()).subscribe({ next: (list) => this.skus.set(list), error: () => this.skus.set([]) });
  }

  protected createMissing(): void {
    const combos = this.missing();
    if (!combos.length || !confirm(`Create ${combos.length} SKU(s) with generated codes?`)) return;
    this.busy.set(true);
    this.message.set(null);
    this.service
      .createMany(this.productId(), combos.map((c) => ({ productVariantId: c.variant?.productVariantId ?? null, productPackagingOptionId: c.option.productPackagingOptionId, skuCode: null, barcode: null, minOrderQuantity: null, maxOrderQuantity: null })))
      .subscribe({
        next: (created) => {
          this.busy.set(false);
          this.message.set({ text: `Created ${created.length} SKU(s): ${created.map((s) => s.skuCode).join(', ')}.`, error: false });
          this.load();
        },
        error: (error) => {
          this.busy.set(false);
          const errors = error?.error?.errors as Record<string, string[]> | undefined;
          this.message.set({ text: 'No SKUs were created.', error: true, details: errors ? Object.values(errors).flat() : [problemDetail(error)] });
        },
      });
  }

  protected toggle(sku: ProductSku): void {
    this.busy.set(true);
    this.service.setActivation(sku.productSkuId, !sku.isActive).subscribe({
      next: () => {
        this.busy.set(false);
        this.load();
      },
      error: (error) => {
        this.busy.set(false);
        this.message.set({ text: problemDetail(error), error: true });
      },
    });
  }
}
