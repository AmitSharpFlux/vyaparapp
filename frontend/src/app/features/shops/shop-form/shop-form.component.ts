import { Component, effect, inject, input, output, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Shop, ShopProfileInput, ShopReferenceData } from '../shop.models';
import {
  errorMessage,
  gstinValidator,
  mobileValidator,
  panMatchesGstinValidator,
  panValidator,
  pinCodeValidator,
} from '../shop-validators';

export interface ShopFormSubmit {
  profile: ShopProfileInput;
  logo: File | null;
}

/** Shop profile form shared by registration and editing. Emits normalized values; the parent persists them. */
@Component({
  selector: 'app-shop-form',
  imports: [ReactiveFormsModule],
  templateUrl: './shop-form.component.html',
})
export class ShopFormComponent {
  private readonly fb = inject(FormBuilder).nonNullable;

  readonly shop = input<Shop | null>(null);
  readonly referenceData = input.required<ShopReferenceData>();
  readonly submitLabel = input('Save');
  readonly busy = input(false);
  readonly allowLogo = input(false);
  readonly defaultCountry = input('India');
  readonly saved = output<ShopFormSubmit>();
  readonly cancelled = output<void>();

  protected readonly logo = signal<File | null>(null);
  protected readonly logoError = signal<string | null>(null);

  readonly form = this.fb.group(
    {
      shopName: ['', [Validators.required, Validators.maxLength(200)]],
      legalBusinessName: ['', Validators.maxLength(200)],
      businessType: ['', Validators.required],
      ownerName: ['', [Validators.required, Validators.maxLength(200)]],
      mobileNumber: ['', [Validators.required, mobileValidator]],
      email: ['', [Validators.required, Validators.email, Validators.maxLength(200)]],
      address: ['', [Validators.required, Validators.maxLength(500)]],
      city: ['', [Validators.required, Validators.maxLength(100)]],
      state: ['', [Validators.required, Validators.maxLength(100)]],
      country: ['India', [Validators.required, Validators.maxLength(100)]],
      pinCode: ['', [Validators.required, pinCodeValidator]],
      gstin: ['', gstinValidator],
      panNumber: ['', panValidator],
      description: ['', Validators.maxLength(1000)],
    },
    { validators: panMatchesGstinValidator },
  );

  constructor() {
    effect(() => {
      const shop = this.shop();
      if (shop) {
        this.form.reset({
          shopName: shop.shopName,
          legalBusinessName: shop.legalBusinessName ?? '',
          businessType: shop.businessType ?? '',
          ownerName: shop.ownerName ?? '',
          mobileNumber: shop.mobileNumber ?? '',
          email: shop.email ?? '',
          address: shop.address ?? '',
          city: shop.city ?? '',
          state: shop.state ?? '',
          country: shop.country ?? this.defaultCountry(),
          pinCode: shop.pinCode ?? '',
          gstin: shop.gstin ?? '',
          panNumber: shop.panNumber ?? '',
          description: shop.description ?? '',
        });
      } else {
        this.form.controls.country.setValue(this.defaultCountry());
      }
    });

    // Mobile and PIN rules depend on the country.
    this.form.controls.country.valueChanges.subscribe(() => {
      this.form.controls.mobileNumber.updateValueAndValidity();
      this.form.controls.pinCode.updateValueAndValidity();
    });
  }

  protected error(field: keyof typeof this.form.controls, label: string): string | null {
    return errorMessage(this.form.controls[field], label);
  }

  protected get panMismatch(): boolean {
    return !!this.form.errors?.['panMismatch'] && (this.form.controls.panNumber.touched || this.form.controls.gstin.touched);
  }

  protected onLogoSelected(event: Event): void {
    const file = (event.target as HTMLInputElement).files?.[0] ?? null;
    const reference = this.referenceData();
    this.logoError.set(null);
    if (file && !reference.allowedLogoContentTypes.includes(file.type)) {
      this.logoError.set('Choose a PNG, JPEG or WebP image.');
      this.logo.set(null);
      return;
    }
    if (file && file.size > reference.maxLogoBytes) {
      this.logoError.set(`The logo must be ${Math.floor(reference.maxLogoBytes / 1024 / 1024)} MB or smaller.`);
      this.logo.set(null);
      return;
    }
    this.logo.set(file);
  }

  protected submit(): void {
    if (this.form.invalid || this.logoError()) {
      this.form.markAllAsTouched();
      return;
    }
    const value = this.form.getRawValue();
    const optional = (text: string) => (text.trim() ? text.trim() : null);
    this.saved.emit({
      profile: {
        ...value,
        shopName: value.shopName.trim(),
        legalBusinessName: optional(value.legalBusinessName),
        gstin: optional(value.gstin)?.toUpperCase() ?? null,
        panNumber: optional(value.panNumber)?.toUpperCase() ?? null,
        description: optional(value.description),
      },
      logo: this.logo(),
    });
  }
}
