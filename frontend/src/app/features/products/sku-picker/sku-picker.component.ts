import { Component, DestroyRef, inject, input, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { catchError, debounceTime, distinctUntilChanged, filter, map, of, switchMap, tap } from 'rxjs';
import { formatQuantity, ProductSku, SkuMatch } from '../product-sku.models';
import { ProductSkuService } from '../product-sku.service';

/**
 * Reusable product selection (e.g. for order entry). Typing "rice" lists every matching SKU grouped by product
 * and variant with packaging and unit details; the user must pick one and confirm it. Only an exact SKU code or
 * barcode is selected without asking. Emits the confirmed SKU.
 */
@Component({
  selector: 'app-sku-picker',
  imports: [ReactiveFormsModule],
  templateUrl: './sku-picker.component.html',
  styles: `
    .candidate { display: flex; flex-wrap: wrap; justify-content: space-between; gap: 8px; width: 100%; padding: 10px 12px; border: 1px solid #e1e8e0; border-radius: 10px; background: #fff; text-align: left; cursor: pointer; }
    .candidate.chosen { border-color: #176b4d; background: #edf5ee; }
    .group { margin: 12px 0 4px; font-weight: 700; }
    .options { display: grid; gap: 6px; }
  `,
})
export class SkuPickerComponent {
  readonly placeholder = input('Product name, SKU code or barcode');
  readonly selected = output<ProductSku>();

  private readonly service = inject(ProductSkuService);
  protected readonly format = formatQuantity;
  protected readonly query = new FormControl('', { nonNullable: true });
  protected readonly result = signal<SkuMatch | null>(null);
  protected readonly searching = signal(false);
  protected readonly failed = signal(false);
  /** Candidate the user clicked; still needs confirmation. */
  protected readonly candidate = signal<ProductSku | null>(null);
  protected readonly confirmed = signal<ProductSku | null>(null);

  constructor() {
    this.query.valueChanges
      .pipe(
        map((v) => v.trim()),
        debounceTime(300),
        distinctUntilChanged(),
        tap(() => {
          this.candidate.set(null);
          this.confirmed.set(null);
          this.failed.set(false);
        }),
        filter((v) => {
          if (!v) this.result.set(null);
          return v.length > 0;
        }),
        tap(() => this.searching.set(true)),
        switchMap((v) => this.service.match(v).pipe(catchError(() => (this.failed.set(true), of(null))))),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe((result) => {
        this.searching.set(false);
        this.result.set(result);
        // Only an exact SKU code or barcode is taken without asking.
        if (result?.status === 'exact') this.accept(result.products[0].variants[0].skus[0]);
      });
  }

  protected choose(sku: ProductSku): void {
    this.candidate.set(sku);
  }

  protected confirm(): void {
    const sku = this.candidate();
    if (sku) this.accept(sku);
  }

  protected clear(): void {
    this.query.setValue('');
  }

  private accept(sku: ProductSku): void {
    this.confirmed.set(sku);
    this.candidate.set(null);
    this.selected.emit(sku);
  }
}
