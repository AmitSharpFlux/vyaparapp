import { Component, computed, effect, inject, input, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { catchError, combineLatest, of, switchMap } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { errorMessage, problemDetail } from '../../../shared/validation/form-validators';
import { ShopPermissions } from '../../shops/shop.models';
import { GstPageContext } from '../gst-page-context.service';
import { GstService } from '../gst.service';
import { GstTaxRate, todayIso } from '../gst.models';

@Component({
  selector: 'app-gst-rates',
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './gst-rates.component.html',
})
export class GstRatesComponent {
  readonly shopId = input.required<string>();
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly context = inject(GstPageContext);
  private readonly gst = inject(GstService);
  private readonly auth = inject(AuthenticationService);
  protected readonly canManage = computed(() => this.auth.hasPermission(ShopPermissions.manageSettings));
  protected readonly shop = toSignal(toObservable(this.shopId).pipe(switchMap((id) => this.context.shop(id)), catchError(() => of(null))));
  private readonly refresh = signal(0);
  protected readonly rates = toSignal(
    combineLatest([toObservable(this.shop), toObservable(this.refresh)]).pipe(
      switchMap(([shop]) => (shop ? this.gst.rates(shop.shopId) : of(null))),
      catchError(() => of(null)),
    ),
    { initialValue: null },
  );
  protected readonly editing = signal<GstTaxRate | null>(null);
  protected readonly today = todayIso();
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly notice = signal<string | null>(null);

  protected readonly form = this.fb.group({
    rateCode: ['', [Validators.required, Validators.maxLength(30), Validators.pattern(/^[A-Za-z0-9_-]+$/)]],
    rateName: ['', [Validators.required, Validators.maxLength(100)]],
    ratePercentage: [0, [Validators.required, Validators.min(0), Validators.max(100)]],
    effectiveFrom: [todayIso(), Validators.required],
    effectiveTo: [''],
  });

  protected fieldError(path: string, label: string): string | null {
    return errorMessage(this.form.get(path), label);
  }

  constructor() {
    effect(() => {
      if (!this.canManage()) this.form.disable({ emitEvent: false });
      else this.form.enable({ emitEvent: false });
    });
  }

  protected choose(rate: GstTaxRate): void {
    this.editing.set(rate);
    this.form.reset({
      rateCode: rate.rateCode,
      rateName: rate.rateName,
      ratePercentage: rate.ratePercentage,
      effectiveFrom: rate.effectiveFrom,
      effectiveTo: rate.effectiveTo ?? '',
    });
    if (rate.effectiveFrom <= this.today) {
      this.form.controls.rateCode.disable({ emitEvent: false });
      this.form.controls.ratePercentage.disable({ emitEvent: false });
      this.form.controls.effectiveFrom.disable({ emitEvent: false });
    }
    this.notice.set(null);
  }

  protected clear(): void {
    this.editing.set(null);
    if (this.canManage()) this.form.enable({ emitEvent: false });
    this.form.reset({ rateCode: '', rateName: '', ratePercentage: 0, effectiveFrom: todayIso(), effectiveTo: '' });
    this.error.set(null);
    this.notice.set(null);
  }

  protected canEdit(rate: GstTaxRate): boolean {
    return rate.effectiveFrom > this.today || rate.effectiveTo === null || rate.effectiveTo >= this.today;
  }

  protected save(): void {
    const shop = this.shop();
    if (!shop || !this.canManage()) return;
    this.form.markAllAsTouched();
    if (this.form.invalid) return;
    const raw = this.form.getRawValue();
    const request = {
      rateCode: raw.rateCode.trim().toUpperCase(),
      rateName: raw.rateName.trim(),
      ratePercentage: Number(raw.ratePercentage),
      effectiveFrom: raw.effectiveFrom,
      effectiveTo: raw.effectiveTo || null,
    };
    const editing = this.editing();
    this.saving.set(true);
    this.error.set(null);
    this.notice.set(null);
    const operation = editing
      ? this.gst.updateRate(shop.shopId, editing.gstTaxRateId, request)
      : this.gst.createRate(shop.shopId, request);
    operation.subscribe({
      next: () => {
        this.saving.set(false);
        this.clear();
        this.notice.set(editing ? 'GST rate updated.' : 'GST rate created.');
        this.refresh.update((value) => value + 1);
      },
      error: (error) => {
        this.saving.set(false);
        this.error.set(problemDetail(error));
      },
    });
  }
}
