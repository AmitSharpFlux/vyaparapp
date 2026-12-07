import { DatePipe } from '@angular/common';
import { Component, inject, input, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { PagedResult } from '../../products/product.models';
import { ProductSku } from '../../products/product-sku.models';
import { ProductSkuService } from '../../products/product-sku.service';
import { SkuPickerComponent } from '../../products/sku-picker/sku-picker.component';
import { formatMoney, PriceHistoryEntry } from '../pricing.models';
import { PricingService } from '../pricing.service';

/** Every recorded price change of one SKU across the shop's price lists, newest first. */
@Component({
  selector: 'app-sku-price-history',
  imports: [RouterLink, DatePipe, SkuPickerComponent],
  templateUrl: './sku-price-history.component.html',
})
export class SkuPriceHistoryComponent implements OnInit {
  /** Query parameter: the SKU to show. */
  readonly skuId = input<string>();

  private readonly pricing = inject(PricingService);
  private readonly skus = inject(ProductSkuService);
  protected readonly money = formatMoney;
  protected readonly sku = signal<ProductSku | null>(null);
  protected readonly history = signal<PagedResult<PriceHistoryEntry> | null>(null);
  protected readonly failed = signal(false);
  protected readonly page = signal(1);

  ngOnInit(): void {
    const id = this.skuId();
    if (id) this.skus.get(id).subscribe({ next: (s) => this.select(s), error: () => this.failed.set(true) });
  }

  protected select(sku: ProductSku): void {
    this.sku.set(sku);
    this.page.set(1);
    this.load();
  }

  protected go(page: number): void {
    this.page.set(page);
    this.load();
  }

  protected change(entry: PriceHistoryEntry): string {
    if (entry.previousPrice === null || entry.newPrice === null) return '';
    const diff = entry.newPrice - entry.previousPrice;
    return `${diff > 0 ? '+' : ''}${diff.toFixed(2)}`;
  }

  private load(): void {
    const sku = this.sku();
    if (!sku) return;
    this.failed.set(false);
    this.pricing.history({ productSkuId: sku.productSkuId, page: this.page(), pageSize: 50 }).subscribe({
      next: (h) => this.history.set(h),
      error: () => this.failed.set(true),
    });
  }
}
