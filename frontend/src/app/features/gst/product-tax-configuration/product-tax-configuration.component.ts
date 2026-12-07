import { Component, computed, inject, input, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { catchError, of, switchMap } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { SkuPickerComponent } from '../../products/sku-picker/sku-picker.component';
import { ProductSku } from '../../products/product-sku.models';
import { ShopPermissions } from '../../shops/shop.models';
import { GstPageContext } from '../gst-page-context.service';
import { GstService } from '../gst.service';
import { GstTaxRate, ProductTaxConfiguration } from '../gst.models';
import { problemDetail } from '../../../shared/validation/form-validators';

@Component({
  selector: 'app-product-tax-configuration',
  imports: [ReactiveFormsModule, RouterLink, SkuPickerComponent],
  templateUrl: './product-tax-configuration.component.html',
})
export class ProductTaxConfigurationComponent {
  readonly shopId = input.required<string>();
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly context = inject(GstPageContext);
  private readonly gst = inject(GstService);
  private readonly auth = inject(AuthenticationService);
  protected readonly canManage = computed(() => this.auth.hasPermission(ShopPermissions.manageSettings));
  protected readonly shop = toSignal(toObservable(this.shopId).pipe(switchMap((id) => this.context.shop(id)), catchError(() => of(null))));
  protected readonly rates = toSignal(
    toObservable(this.shop).pipe(switchMap((shop) => (shop ? this.gst.rates(shop.shopId) : of(null))), catchError(() => of(null))),
    { initialValue: null },
  );
  protected readonly selectedSku = signal<ProductSku | null>(null);
  protected readonly configuration = signal<ProductTaxConfiguration | null>(null);
  protected readonly loading = signal(false);
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly notice = signal<string | null>(null);

  protected readonly form = this.fb.group({
    scope: ['sku', Validators.required],
    gstTaxRateId: [''],
    isTaxExempt: [false],
    hsnSacCode: ['', Validators.pattern(/^[0-9]{4,8}$/)],
  });

  constructor() {
    this.form.controls.isTaxExempt.valueChanges.subscribe((exempt) => {
      if (exempt) this.form.controls.gstTaxRateId.setValue('');
      this.form.controls.gstTaxRateId.setValidators(exempt ? [] : [Validators.required]);
      this.form.controls.gstTaxRateId.updateValueAndValidity();
    });
  }

  protected selectSku(sku: ProductSku): void {
    const shop = this.shop();
    if (!shop) return;
    this.selectedSku.set(sku);
    this.loading.set(true);
    this.error.set(null);
    this.notice.set(null);
    this.gst.configurations(shop.shopId, sku.product.productId).subscribe({
      next: (configurations) => {
        const found = configurations.find((item) => item.productSkuId === sku.productSkuId)
          ?? configurations.find((item) => item.productSkuId === null)
          ?? null;
        this.configuration.set(found);
        this.form.reset({
          scope: found?.productSkuId === null ? 'product' : 'sku',
          gstTaxRateId: found?.gstTaxRateId ?? '',
          isTaxExempt: found?.isTaxExempt ?? false,
          hsnSacCode: found?.hsnSacCode ?? '',
        });
        this.form.controls.gstTaxRateId.setValidators(found?.isTaxExempt ? [] : [Validators.required]);
        this.form.controls.gstTaxRateId.updateValueAndValidity({ emitEvent: false });
        this.loading.set(false);
      },
      error: (error) => {
        this.loading.set(false);
        this.error.set(problemDetail(error));
      },
    });
  }

  protected save(): void {
    const shop = this.shop();
    const sku = this.selectedSku();
    if (!shop || !sku || !this.canManage()) return;
    this.form.markAllAsTouched();
    if (this.form.invalid) return;
    const value = this.form.getRawValue();
    this.saving.set(true);
    this.error.set(null);
    this.notice.set(null);
    this.gst.saveConfiguration(shop.shopId, sku.product.productId, {
      productSkuId: value.scope === 'sku' ? sku.productSkuId : null,
      gstTaxRateId: value.isTaxExempt ? null : value.gstTaxRateId,
      isTaxExempt: value.isTaxExempt,
      hsnSacCode: value.hsnSacCode.trim() || null,
    }).subscribe({
      next: (saved) => {
        this.saving.set(false);
        this.configuration.set(saved);
        this.notice.set('Product tax configuration saved.');
      },
      error: (error) => {
        this.saving.set(false);
        this.error.set(problemDetail(error));
      },
    });
  }
}
