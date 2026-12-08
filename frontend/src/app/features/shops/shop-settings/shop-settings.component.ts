import { Component, computed, effect, inject, input, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { catchError, combineLatest, map, of, switchMap } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { ShopPermissions, ShopSettings } from '../shop.models';
import { ShopService } from '../shop.service';
import { ShopSettingsService } from '../shop-settings.service';
import { applyServerErrors, errorMessage, gstinValidator } from '../shop-validators';

const FALLBACK_TIME_ZONES = ['Asia/Kolkata', 'Asia/Dubai', 'Asia/Kathmandu', 'Asia/Dhaka', 'Asia/Colombo', 'UTC'];

/** Per-shop business settings. Read-only unless the user holds shop_settings.manage. */
@Component({
  selector: 'app-shop-settings',
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './shop-settings.component.html',
  styleUrl: './shop-settings.component.scss',
})
export class ShopSettingsComponent {
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly shops = inject(ShopService);
  private readonly settingsService = inject(ShopSettingsService);
  private readonly auth = inject(AuthenticationService);

  /** A shop id, or "current" for the active shop. */
  readonly shopId = input.required<string>();
  protected readonly canEdit = computed(() => this.auth.hasPermission(ShopPermissions.manageSettings));
  protected readonly referenceData = toSignal(this.shops.getReferenceData());
  protected readonly timeZones =
    (Intl as unknown as { supportedValuesOf?: (key: string) => string[] }).supportedValuesOf?.('timeZone') ?? FALLBACK_TIME_ZONES;
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly notice = signal<string | null>(null);

  private readonly data = toSignal(
    combineLatest([toObservable(this.shopId), toObservable(this.auth.activeShopId)]).pipe(
      switchMap(([id]) => (id === 'current' ? this.shops.getCurrent() : this.shops.get(id))),
      switchMap((shop) => this.settingsService.get(shop.shopId).pipe(map((settings) => ({ shop, settings })))),
      catchError(() => of(null)),
    ),
  );
  protected readonly shop = computed(() => this.data()?.shop);
  protected readonly loadFailed = computed(() => this.data() === null);

  readonly form = this.fb.group({
    general: this.fb.group({
      displayName: ['', Validators.maxLength(200)],
      defaultLanguage: ['', Validators.required],
      timeZone: ['', Validators.required],
      dateFormat: ['', Validators.required],
      currencyCode: ['', Validators.required],
    }),
    billing: this.fb.group({
      invoiceFooterText: ['', Validators.maxLength(500)],
      invoiceTermsText: ['', Validators.maxLength(2000)],
      invoicePaymentInstructions: ['', Validators.maxLength(1000)],
      showLogoOnInvoice: [true],
      defaultPaymentTermsDays: [0, [Validators.required, Validators.min(0), Validators.max(365)]],
    }),
    tax: this.fb.group({
      gstEnabled: [false],
      gstCalculationMode: ['exclusive', Validators.required],
      businessGstin: ['', gstinValidator],
    }),
    orders: this.fb.group({
      priceLockMode: ['', Validators.required],
      orderNumberPrefix: ['ORD-', [Validators.required, Validators.maxLength(20), Validators.pattern(/^[A-Za-z0-9/_-]+$/)]],
      requireOwnerConfirmation: [true],
      allowPartialFulfillment: [true],
    }),
    inventory: this.fb.group({
      inventoryEnabled: [false],
      allowNegativeStock: [false],
    }),
  });

  constructor() {
    effect(() => {
      const loaded = this.data();
      if (loaded) this.patch(loaded.settings);
    });
    effect(() => {
      if (this.canEdit()) this.form.enable({ emitEvent: false });
      else this.form.disable({ emitEvent: false });
      this.syncNegativeStock();
    });

    const tax = this.form.controls.tax.controls;
    tax.gstEnabled.valueChanges.subscribe((enabled) => {
      tax.businessGstin.setValidators(enabled ? [Validators.required, gstinValidator] : gstinValidator);
      tax.businessGstin.updateValueAndValidity();
    });
    const inventory = this.form.controls.inventory.controls;
    inventory.inventoryEnabled.valueChanges.subscribe((enabled) => {
      if (!enabled) inventory.allowNegativeStock.setValue(false);
      this.syncNegativeStock();
    });
  }

  protected error$(path: string, label: string): string | null {
    return errorMessage(this.form.get(path), label);
  }

  protected save(): void {
    const shop = this.shop();
    if (!shop || !this.canEdit()) return;
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const value = this.form.getRawValue();
    const optional = (text: string) => (text.trim() ? text.trim() : null);
    this.busy.set(true);
    this.error.set(null);
    this.notice.set(null);
    this.settingsService
      .update(shop.shopId, {
        ...value,
        general: { ...value.general, displayName: optional(value.general.displayName) },
        billing: {
          ...value.billing,
          invoiceFooterText: optional(value.billing.invoiceFooterText),
          invoiceTermsText: optional(value.billing.invoiceTermsText),
          invoicePaymentInstructions: optional(value.billing.invoicePaymentInstructions),
        },
        tax: { ...value.tax, businessGstin: optional(value.tax.businessGstin)?.toUpperCase() ?? null },
      })
      .subscribe({
        next: (settings) => {
          this.busy.set(false);
          this.patch(settings);
          this.notice.set('Settings saved.');
        },
        error: (err) => {
          this.busy.set(false);
          this.error.set(applyServerErrors(this.form, err));
        },
      });
  }

  /** Negative stock is only meaningful while inventory management is enabled. */
  private syncNegativeStock(): void {
    const inventory = this.form.controls.inventory.controls;
    if (this.canEdit() && inventory.inventoryEnabled.value) inventory.allowNegativeStock.enable({ emitEvent: false });
    else inventory.allowNegativeStock.disable({ emitEvent: false });
  }

  private patch(settings: ShopSettings): void {
    this.form.reset({
      general: { ...settings.general, displayName: settings.general.displayName ?? '' },
      billing: {
        ...settings.billing,
        invoiceFooterText: settings.billing.invoiceFooterText ?? '',
        invoiceTermsText: settings.billing.invoiceTermsText ?? '',
        invoicePaymentInstructions: settings.billing.invoicePaymentInstructions ?? '',
      },
      tax: { ...settings.tax, businessGstin: settings.tax.businessGstin ?? '' },
      orders: settings.orders,
      inventory: settings.inventory,
    });
    this.syncNegativeStock();
  }
}
