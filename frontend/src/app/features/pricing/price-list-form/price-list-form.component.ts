import { Component, computed, inject, input, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { applyServerErrors, errorMessage, problemDetail } from '../../../shared/validation/form-validators';
import { PRICE_LIST_TYPES, PriceList, PriceListInput, PriceListType } from '../pricing.models';
import { PriceListService } from '../price-list.service';

const CURRENCIES = ['INR', 'USD', 'AED', 'NPR', 'BDT', 'LKR'];

/** Create or edit a price list (name, code, type, currency, dates, default). */
@Component({
  selector: 'app-price-list-form',
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './price-list-form.component.html',
})
export class PriceListFormComponent implements OnInit {
  readonly priceListId = input<string>();

  private readonly service = inject(PriceListService);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly types = PRICE_LIST_TYPES;
  protected readonly currencies = CURRENCIES;
  protected readonly isEdit = computed(() => !!this.priceListId());
  protected readonly list = signal<PriceList | null>(null);
  protected readonly loading = signal(false);
  protected readonly saving = signal(false);
  protected readonly formError = signal<string | null>(null);

  protected readonly form = this.fb.group({
    priceListName: ['', [Validators.required, Validators.maxLength(100)]],
    priceListCode: ['', [Validators.maxLength(30), Validators.pattern(/^[A-Za-z0-9][A-Za-z0-9_-]{0,29}$/)]],
    priceListType: ['retail' as PriceListType],
    currencyCode: [''],
    description: ['', Validators.maxLength(500)],
    effectiveFrom: [''],
    effectiveTo: [''],
    isDefault: [false],
  });

  ngOnInit(): void {
    const id = this.priceListId();
    if (!id) return;
    this.loading.set(true);
    this.form.controls.priceListCode.addValidators(Validators.required);
    this.form.controls.effectiveFrom.addValidators(Validators.required);
    this.service.get(id).subscribe({
      next: (l) => {
        this.list.set(l);
        this.form.patchValue({ priceListName: l.priceListName, priceListCode: l.priceListCode, priceListType: l.priceListType, currencyCode: l.currencyCode, description: l.description ?? '', effectiveFrom: l.effectiveFrom, effectiveTo: l.effectiveTo ?? '' });
        this.loading.set(false);
      },
      error: (error) => {
        this.loading.set(false);
        this.formError.set(problemDetail(error, 'The price list could not be loaded.'));
      },
    });
  }

  protected error(path: string, label: string): string | null {
    const control = this.form.get(path);
    if (control?.hasError('pattern') && (control.touched || control.dirty)) return 'Use letters, digits, - or _.';
    return errorMessage(control, label);
  }

  protected datesInvalid(): boolean {
    const v = this.form.getRawValue();
    return !!v.effectiveFrom && !!v.effectiveTo && v.effectiveTo < v.effectiveFrom;
  }

  protected submit(): void {
    this.formError.set(null);
    this.form.markAllAsTouched();
    if (this.form.invalid || this.datesInvalid()) return;
    const v = this.form.getRawValue();
    const input: PriceListInput = {
      priceListName: v.priceListName.trim(),
      priceListCode: v.priceListCode.trim().toUpperCase() || null,
      description: v.description.trim() || null,
      priceListType: v.priceListType,
      currencyCode: v.currencyCode || null,
      effectiveFrom: v.effectiveFrom || null,
      effectiveTo: v.effectiveTo || null,
      isDefault: v.isDefault,
    };
    const id = this.priceListId();
    this.saving.set(true);
    (id ? this.service.update(id, input) : this.service.create(input)).subscribe({
      next: (saved) => {
        this.saving.set(false);
        this.router.navigate(['/pricing', saved.priceListId]);
      },
      error: (error) => {
        this.saving.set(false);
        this.formError.set(error?.status === 409 ? problemDetail(error) : applyServerErrors(this.form, error));
      },
    });
  }
}
