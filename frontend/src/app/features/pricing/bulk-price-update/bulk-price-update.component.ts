import { Component, computed, inject, input, OnInit, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { catchError, of } from 'rxjs';
import { problemDetail } from '../../../shared/validation/form-validators';
import { categoryOptions, ProductCategory } from '../../categories/product-category.models';
import { ProductCategoryService } from '../../categories/product-category.service';
import { BulkMode, BulkPreview, BulkRequest, formatMoney, PriceList, todayIso } from '../pricing.models';
import { PriceListService } from '../price-list.service';

/**
 * Percentage or fixed-amount price changes for a category or the whole list. Step 1 previews every affected SKU
 * with old and new prices; step 2 applies exactly that preview after confirmation.
 */
@Component({
  selector: 'app-bulk-price-update',
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './bulk-price-update.component.html',
  styles: `.up { color: #a1433e; } .down { color: #176b4d; }`,
})
export class BulkPriceUpdateComponent implements OnInit {
  readonly priceListId = input.required<string>();

  private readonly service = inject(PriceListService);
  protected readonly money = formatMoney;
  protected readonly list = signal<PriceList | null>(null);
  protected readonly preview = signal<BulkPreview | null>(null);
  protected readonly busy = signal(false);
  protected readonly message = signal<{ text: string; error: boolean } | null>(null);
  private readonly categories = toSignal(inject(ProductCategoryService).list().pipe(catchError(() => of([] as ProductCategory[]))), { initialValue: [] as ProductCategory[] });
  protected readonly categoryChoices = computed(() => categoryOptions(this.categories()));
  protected readonly roundingSteps = [0.01, 0.05, 0.1, 0.5, 1, 5, 10];

  protected readonly form = inject(FormBuilder).nonNullable.group({
    mode: ['percentage' as Exclude<BulkMode, 'set'>],
    value: ['', [Validators.required, Validators.pattern(/^[-+]?\d+(\.\d{1,2})?$/)]],
    categoryId: [''],
    roundTo: ['0.01'],
    effectiveFrom: [todayIso()],
    reason: ['', [Validators.required, Validators.maxLength(500)]],
  });

  ngOnInit(): void {
    this.service.get(this.priceListId()).subscribe({ next: (l) => this.list.set(l), error: (e) => this.message.set({ text: problemDetail(e, 'The price list could not be loaded.'), error: true }) });
    // Any change to the inputs invalidates the preview, so a confirmation always matches what is shown.
    this.form.valueChanges.subscribe(() => this.preview.set(null));
  }

  protected review(): void {
    this.form.markAllAsTouched();
    this.message.set(null);
    if (this.form.invalid || Number(this.form.controls.value.value) === 0) {
      this.message.set({ text: 'Enter a non-zero change (up to 2 decimals) and a reason.', error: true });
      return;
    }
    this.busy.set(true);
    this.service.previewBulk(this.priceListId(), this.request(null)).subscribe({
      next: (p) => {
        this.busy.set(false);
        this.preview.set(p);
      },
      error: (e) => {
        this.busy.set(false);
        this.message.set({ text: problemDetail(e), error: true });
      },
    });
  }

  protected apply(): void {
    const p = this.preview();
    if (!p || !confirm(`Change ${p.changeCount} price(s) from ${p.effectiveFrom}? Every change is recorded in history.`)) return;
    this.busy.set(true);
    this.service.applyBulk(this.priceListId(), this.request(p.previewToken)).subscribe({
      next: (r) => {
        this.busy.set(false);
        this.preview.set(null);
        this.message.set({ text: `Updated ${r.appliedCount} price(s), effective ${r.effectiveFrom}.`, error: false });
      },
      error: (e) => {
        this.busy.set(false);
        if (e?.error?.code === 'preview_outdated') this.preview.set(null);
        this.message.set({ text: problemDetail(e), error: true });
      },
    });
  }

  private request(previewToken: string | null): BulkRequest {
    const v = this.form.getRawValue();
    return {
      mode: v.mode,
      value: Number(v.value),
      roundTo: Number(v.roundTo),
      categoryId: v.categoryId || null,
      effectiveFrom: v.effectiveFrom || null,
      reason: v.reason.trim(),
      previewToken,
    };
  }
}
