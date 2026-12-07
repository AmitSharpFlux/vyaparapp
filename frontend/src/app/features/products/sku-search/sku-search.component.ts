import { Component, inject, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { problemDetail } from '../../../shared/validation/form-validators';
import { formatQuantity, ProductSku, QuantityCheck, quantityProblems } from '../product-sku.models';
import { ProductSkuService } from '../product-sku.service';
import { SkuPickerComponent } from '../sku-picker/sku-picker.component';

/** Barcode/SKU code lookup, product selection without guessing, and an order-quantity check. */
@Component({
  selector: 'app-sku-search',
  imports: [ReactiveFormsModule, RouterLink, SkuPickerComponent],
  templateUrl: './sku-search.component.html',
})
export class SkuSearchComponent {
  private readonly service = inject(ProductSkuService);
  protected readonly format = formatQuantity;
  protected readonly code = new FormControl('', { nonNullable: true });
  protected readonly quantity = new FormControl('1', { nonNullable: true });
  protected readonly sku = signal<ProductSku | null>(null);
  protected readonly lookupError = signal<string | null>(null);
  protected readonly check = signal<QuantityCheck | null>(null);
  protected readonly localProblems = signal<string[]>([]);

  /** Scanners type the code and press Enter. */
  protected lookup(): void {
    const value = this.code.value.trim();
    this.lookupError.set(null);
    if (!value) return;
    this.service.lookup(value).subscribe({
      next: (sku) => this.show(sku),
      error: (error) => {
        this.sku.set(null);
        this.lookupError.set(error?.status === 404 ? `No SKU has the code or barcode "${value}".` : problemDetail(error));
      },
    });
  }

  protected show(sku: ProductSku): void {
    this.sku.set(sku);
    this.check.set(null);
    this.quantity.setValue(formatQuantity(sku.minOrderQuantity));
    this.localProblems.set([]);
  }

  protected checkQuantity(): void {
    const sku = this.sku();
    const value = Number(this.quantity.value);
    if (!sku) return;
    this.localProblems.set(quantityProblems(sku, value));
    this.service.checkQuantity(sku.productSkuId, value).subscribe({ next: (result) => this.check.set(result) });
  }
}
