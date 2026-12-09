import { Component, inject, input, output, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { catchError, debounceTime, distinctUntilChanged, map, of, switchMap } from 'rxjs';
import { ProductSkuService } from '../../products/product-sku.service';
import { SkuChoice } from '../inventory.models';

/** Search active SKUs by name, code or barcode and pick one. */
@Component({
  selector: 'app-sku-picker',
  template: `
    @if (selected(); as sku) {
      <span class="sku-chosen">
        <strong>{{ sku.skuCode }}</strong> {{ sku.productName }}
        <button class="ui-btn ui-btn-secondary" type="button" (click)="clear()" [attr.aria-label]="'Change SKU ' + sku.skuCode">Change</button>
      </span>
    } @else {
      <input type="search" [placeholder]="placeholder()" [value]="term()" (input)="term.set($any($event.target).value)"
             [attr.aria-label]="label()" autocomplete="off" />
      @if (results().length) {
        <ul class="sku-results" role="listbox" [attr.aria-label]="label() + ' results'">
          @for (sku of results(); track sku.productSkuId) {
            <li role="option" aria-selected="false">
              <button type="button" (click)="choose(sku)"><strong>{{ sku.skuCode }}</strong> {{ sku.productName }} · {{ sku.unitName }}</button>
            </li>
          }
        </ul>
      }
    }
  `,
  styles: [`
    :host { position: relative; display: block; }
    .sku-chosen { display: inline-flex; gap: .5rem; align-items: center; }
    .sku-results { position: absolute; z-index: 5; list-style: none; margin: 0; padding: 0; background: var(--ui-surface, #fff);
      border: 1px solid var(--ui-border, #ccc); width: 100%; max-height: 14rem; overflow: auto; }
    .sku-results button { width: 100%; text-align: left; padding: .4rem .6rem; background: none; border: 0; cursor: pointer; }
    .sku-results button:hover, .sku-results button:focus { background: var(--ui-hover, #f2f2f2); }
  `],
})
export class SkuPickerComponent {
  private readonly skus = inject(ProductSkuService);

  readonly label = input('SKU');
  readonly placeholder = input('Search product, SKU code or barcode');
  readonly selected = input<SkuChoice | null>(null);
  readonly picked = output<SkuChoice | null>();

  protected readonly term = signal('');
  protected readonly results = toSignal(
    toObservable(this.term).pipe(
      debounceTime(250),
      map((term) => term.trim()),
      distinctUntilChanged(),
      switchMap((term) =>
        term.length < 2
          ? of<SkuChoice[]>([])
          : this.skus.search({ search: term, isActive: true, page: 1, pageSize: 10 }).pipe(
              map((page) => page.items.map((sku): SkuChoice => ({
                productSkuId: sku.productSkuId,
                skuCode: sku.skuCode,
                productName: sku.product.productName + (sku.variant ? ` ${sku.variant.variantName}` : '') + ` (${sku.packagingName})`,
                unitName: sku.sellingUnit.unitName,
              }))),
              catchError(() => of<SkuChoice[]>([])),
            ),
      ),
    ),
    { initialValue: [] as SkuChoice[] },
  );

  protected choose(sku: SkuChoice): void {
    this.term.set('');
    this.picked.emit(sku);
  }

  protected clear(): void {
    this.picked.emit(null);
  }
}
