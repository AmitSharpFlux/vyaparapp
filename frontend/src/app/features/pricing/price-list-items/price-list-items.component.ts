import { Component, computed, DestroyRef, inject, input, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { catchError, debounceTime, distinctUntilChanged, map, of } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { problemDetail } from '../../../shared/validation/form-validators';
import { categoryOptions, ProductCategory } from '../../categories/product-category.models';
import { ProductCategoryService } from '../../categories/product-category.service';
import { BulkPreview, formatMoney, PriceList, priceProblem, PricingPermissions, SkuPriceRow, SkuPricesPage, todayIso } from '../pricing.models';
import { PriceListService } from '../price-list.service';

/**
 * Prices of one list: search and filter SKUs, edit several prices inline, review old → new, then confirm with a
 * reason. Saving goes through the bulk "set" operation, so every change is previewed and recorded in history.
 */
@Component({
  selector: 'app-price-list-items',
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './price-list-items.component.html',
  styles: `
    .price-input { width: 110px; padding: 6px 8px; border: 1px solid #cbd8cf; border-radius: 8px; text-align: right; }
    .price-input.edited { border-color: #176b4d; background: #edf5ee; }
    .price-input.invalid { border-color: #c0504a; }
    .up { color: #a1433e; } .down { color: #176b4d; }
  `,
})
export class PriceListItemsComponent implements OnInit {
  readonly priceListId = input.required<string>();

  private readonly service = inject(PriceListService);
  private readonly auth = inject(AuthenticationService);
  protected readonly permissions = PricingPermissions;
  protected readonly can = (code: string) => this.auth.hasPermission(code);
  protected readonly money = formatMoney;

  protected readonly list = signal<PriceList | null>(null);
  protected readonly page = signal<SkuPricesPage | null>(null);
  protected readonly failed = signal(false);
  protected readonly loading = signal(false);
  protected readonly searchControl = new FormControl('', { nonNullable: true });
  protected readonly criteria = signal({ search: '', categoryId: '', prices: 'all', page: 1 });
  private readonly categories = toSignal(inject(ProductCategoryService).list().pipe(catchError(() => of([] as ProductCategory[]))), { initialValue: [] as ProductCategory[] });
  protected readonly categoryChoices = computed(() => categoryOptions(this.categories()));

  /** Edited prices by SKU id (raw text as typed). Survives paging. */
  protected readonly edits = signal<Record<string, string>>({});
  /** Each edited SKU's minimum selling quantity, captured when edited so it is kept unchanged. */
  private readonly editMins = new Map<string, number | null>();
  protected readonly editCount = computed(() => Object.keys(this.edits()).length);
  protected readonly editErrors = computed(() => Object.values(this.edits()).filter((v) => priceProblem(v) !== null).length);
  protected readonly preview = signal<BulkPreview | null>(null);
  protected readonly reason = new FormControl('', { nonNullable: true });
  protected readonly effectiveFrom = new FormControl(todayIso(), { nonNullable: true });
  protected readonly busy = signal(false);
  protected readonly message = signal<{ text: string; error: boolean } | null>(null);

  constructor() {
    this.searchControl.valueChanges
      .pipe(debounceTime(300), map((v) => v.trim()), distinctUntilChanged(), takeUntilDestroyed(inject(DestroyRef)))
      .subscribe((search) => this.patch({ search }));
  }

  ngOnInit(): void {
    this.service.get(this.priceListId()).subscribe({ next: (l) => this.list.set(l), error: () => this.failed.set(true) });
    this.load();
  }

  protected patch(change: Partial<{ search: string; categoryId: string; prices: string; page: number }>): void {
    this.criteria.update((c) => ({ ...c, ...change, page: change.page ?? 1 }));
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    const c = this.criteria();
    this.service.items(this.priceListId(), { search: c.search, categoryId: c.categoryId, prices: c.prices, page: c.page, pageSize: 50 }).subscribe({
      next: (p) => {
        this.page.set(p);
        this.loading.set(false);
      },
      error: () => {
        this.loading.set(false);
        this.failed.set(true);
      },
    });
  }

  protected value(row: SkuPriceRow): string {
    return this.edits()[row.sku.productSkuId] ?? (row.currentPrice ? row.currentPrice.sellingPrice.toFixed(2) : '');
  }

  protected edit(row: SkuPriceRow, raw: string): void {
    const original = row.currentPrice ? row.currentPrice.sellingPrice.toFixed(2) : '';
    this.edits.update((all) => {
      const next = { ...all };
      if (raw.trim() === original || (!raw.trim() && !original)) delete next[row.sku.productSkuId];
      else next[row.sku.productSkuId] = raw;
      return next;
    });
    this.editMins.set(row.sku.productSkuId, row.currentPrice?.minSellingQuantity ?? null);
    this.edits.update((all) => {
      if (all[row.sku.productSkuId] === undefined) this.editMins.delete(row.sku.productSkuId);
      return all;
    });
    this.preview.set(null);
  }

  protected problem(row: SkuPriceRow): string | null {
    const raw = this.edits()[row.sku.productSkuId];
    return raw === undefined ? null : priceProblem(raw);
  }

  protected discard(): void {
    this.edits.set({});
    this.editMins.clear();
    this.preview.set(null);
  }

  protected review(): void {
    if (this.editErrors() > 0) return;
    this.busy.set(true);
    this.message.set(null);
    this.service.previewBulk(this.priceListId(), this.request(null)).subscribe({
      next: (p) => {
        this.busy.set(false);
        this.preview.set(p);
      },
      error: (error) => {
        this.busy.set(false);
        this.message.set({ text: problemDetail(error), error: true });
      },
    });
  }

  protected confirm(): void {
    const preview = this.preview();
    if (!preview || !this.reason.value.trim()) {
      this.message.set({ text: 'Give a reason for these price changes.', error: true });
      return;
    }
    this.busy.set(true);
    this.service.applyBulk(this.priceListId(), this.request(preview.previewToken)).subscribe({
      next: (r) => {
        this.busy.set(false);
        this.message.set({ text: `Saved ${r.appliedCount} price change(s), effective ${r.effectiveFrom}.`, error: false });
        this.discard();
        this.reason.setValue('');
        this.load();
      },
      error: (error) => {
        this.busy.set(false);
        this.message.set({ text: problemDetail(error), error: true });
        if (error?.error?.code === 'preview_outdated') this.preview.set(null);
      },
    });
  }

  protected remove(row: SkuPriceRow): void {
    const reason = prompt(`Remove the price of ${row.sku.skuCode} from today? Give a reason:`)?.trim();
    if (!reason) return;
    this.busy.set(true);
    this.service.removePrice(this.priceListId(), row.sku.productSkuId, reason).subscribe({
      next: () => {
        this.busy.set(false);
        this.message.set({ text: `Removed the price of ${row.sku.skuCode}.`, error: false });
        this.load();
      },
      error: (error) => {
        this.busy.set(false);
        this.message.set({ text: problemDetail(error), error: true });
      },
    });
  }

  private request(previewToken: string | null) {
    return {
      mode: 'set' as const,
      items: Object.entries(this.edits()).map(([productSkuId, raw]) => ({ productSkuId, sellingPrice: Number(raw), minSellingQuantity: this.editMins.get(productSkuId) ?? null })),
      effectiveFrom: this.effectiveFrom.value || null,
      reason: this.reason.value.trim() || 'Price review',
      previewToken,
    };
  }
}
