import { Component, computed, ElementRef, inject, input, OnInit, signal, viewChild } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { catchError, of } from 'rxjs';
import {
  applyServerErrors,
  errorMessage,
  gstinValidator,
  mobileValidator,
  panMatchesGstinValidator,
  panValidator,
  pinCodeValidator,
} from '../../../shared/validation/form-validators';
import { Customer, CustomerInput, DuplicateReasonLabels, PossibleDuplicate } from '../customer.models';
import { CustomerService, possibleDuplicatesFrom } from '../customer.service';

const clean = (value: string | null | undefined): string | null => {
  const trimmed = (value ?? '').trim();
  return trimmed ? trimmed : null;
};

/** Create and edit a customer. Possible duplicates are shown for the user to decide; nothing is merged. */
@Component({
  selector: 'app-customer-form',
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './customer-form.component.html',
})
export class CustomerFormComponent implements OnInit {
  /** Bound from the route; absent when creating. */
  readonly customerId = input<string>();

  private readonly customers = inject(CustomerService);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly dialog = viewChild<ElementRef<HTMLDialogElement>>('duplicateDialog');

  protected readonly types = toSignal(this.customers.types().pipe(catchError(() => of([]))), { initialValue: [] });
  protected readonly isEdit = computed(() => !!this.customerId());
  protected readonly loading = signal(false);
  protected readonly loadError = signal<string | null>(null);
  protected readonly saving = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly duplicates = signal<PossibleDuplicate[]>([]);
  protected readonly earlyWarning = signal<PossibleDuplicate[]>([]);
  protected readonly reasonLabels = DuplicateReasonLabels;

  protected readonly form = this.fb.group(
    {
      customerName: ['', [Validators.required, Validators.maxLength(200)]],
      customerTypeId: ['', Validators.required],
      mobileNumber: ['', [Validators.required, mobileValidator]],
      alternateMobileNumber: ['', mobileValidator],
      whatsAppNumber: ['', mobileValidator],
      email: ['', [Validators.email, Validators.maxLength(200)]],
      companyName: ['', Validators.maxLength(200)],
      gstin: ['', gstinValidator],
      panNumber: ['', panValidator],
      billingAddressLine1: ['', [Validators.required, Validators.maxLength(250)]],
      billingAddressLine2: ['', Validators.maxLength(250)],
      city: ['', [Validators.required, Validators.maxLength(100)]],
      state: ['', [Validators.required, Validators.maxLength(100)]],
      country: ['India', [Validators.required, Validators.maxLength(100)]],
      pinCode: ['', [Validators.required, pinCodeValidator]],
      notes: ['', Validators.maxLength(2000)],
      addDelivery: [false],
      delivery: this.fb.group({
        label: [''],
        contactName: [''],
        contactPhone: ['', mobileValidator],
        addressLine1: [''],
        city: [''],
        state: [''],
        country: ['India'],
        pinCode: ['', pinCodeValidator],
      }),
    },
    { validators: panMatchesGstinValidator },
  );

  ngOnInit(): void {
    // Country drives the phone and PIN rules, so re-check those when it changes.
    this.form.controls.country.valueChanges.subscribe(() => {
      for (const name of ['mobileNumber', 'alternateMobileNumber', 'whatsAppNumber', 'pinCode'] as const) {
        this.form.controls[name].updateValueAndValidity({ emitEvent: false });
      }
    });

    const id = this.customerId();
    if (!id) {
      this.customers.types().subscribe((types) => {
        if (!this.form.controls.customerTypeId.value && types.length) this.form.controls.customerTypeId.setValue(types[0].customerTypeId);
      });
      return;
    }
    this.loading.set(true);
    this.customers.get(id).subscribe({
      next: (customer) => {
        this.fill(customer);
        this.loading.set(false);
      },
      error: (error) => {
        this.loading.set(false);
        this.loadError.set(error?.status === 404 ? 'This customer does not exist.' : 'The customer could not be loaded.');
      },
    });
  }

  protected error(path: string, label: string): string | null {
    return errorMessage(this.form.get(path), label);
  }

  protected panMismatch(): boolean {
    return this.form.hasError('panMismatch') && this.form.controls.panNumber.touched;
  }

  /** Early, non-blocking warning while typing the identifying fields. */
  protected checkEarly(): void {
    const v = this.form.getRawValue();
    const probe = { mobileNumber: clean(v.mobileNumber), whatsAppNumber: clean(v.whatsAppNumber), alternateMobileNumber: clean(v.alternateMobileNumber), gstin: clean(v.gstin)?.toUpperCase() ?? null };
    if (!probe.mobileNumber && !probe.whatsAppNumber && !probe.gstin) return;
    if (this.form.controls.mobileNumber.invalid && this.form.controls.gstin.invalid) return;
    this.customers.checkDuplicates(probe, this.customerId()).pipe(catchError(() => of([]))).subscribe((found) => this.earlyWarning.set(found));
  }

  protected submit(confirmDuplicate = false): void {
    this.formError.set(null);
    this.syncDeliveryValidators();
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.formError.set('Please correct the highlighted fields.');
      return;
    }
    const input = this.toInput(confirmDuplicate);
    const id = this.customerId();
    this.saving.set(true);
    (id ? this.customers.update(id, input) : this.customers.create(input)).subscribe({
      next: (customer) => {
        this.saving.set(false);
        this.closeDialog();
        this.router.navigate(['/customers', customer.customerId]);
      },
      error: (error) => {
        this.saving.set(false);
        const matches = possibleDuplicatesFrom(error);
        if (matches) {
          this.duplicates.set(matches);
          this.dialog()?.nativeElement.showModal();
          return;
        }
        this.formError.set(applyServerErrors(this.form, error));
      },
    });
  }

  protected closeDialog(): void {
    this.dialog()?.nativeElement.close();
  }

  private syncDeliveryValidators(): void {
    const group = this.form.controls.delivery.controls;
    for (const name of ['addressLine1', 'city', 'state', 'country', 'pinCode'] as const) {
      const control = group[name];
      if (this.form.controls.addDelivery.value) control.addValidators(Validators.required);
      else control.removeValidators(Validators.required);
      control.updateValueAndValidity({ emitEvent: false });
    }
  }

  private toInput(confirmDuplicate: boolean): CustomerInput {
    const v = this.form.getRawValue();
    const d = v.delivery;
    return {
      customerName: v.customerName.trim(),
      customerTypeId: v.customerTypeId,
      mobileNumber: v.mobileNumber.trim(),
      alternateMobileNumber: clean(v.alternateMobileNumber),
      whatsAppNumber: clean(v.whatsAppNumber),
      email: clean(v.email),
      companyName: clean(v.companyName),
      gstin: clean(v.gstin)?.toUpperCase() ?? null,
      panNumber: clean(v.panNumber)?.toUpperCase() ?? null,
      billingAddressLine1: v.billingAddressLine1.trim(),
      billingAddressLine2: clean(v.billingAddressLine2),
      city: v.city.trim(),
      state: v.state.trim(),
      country: v.country.trim(),
      pinCode: v.pinCode.trim(),
      notes: clean(v.notes),
      confirmDuplicate,
      deliveryAddress:
        !this.isEdit() && v.addDelivery
          ? { label: clean(d.label), contactName: clean(d.contactName), contactPhone: clean(d.contactPhone), addressLine1: d.addressLine1.trim(), addressLine2: null, landmark: null, city: d.city.trim(), state: d.state.trim(), country: d.country.trim(), pinCode: d.pinCode.trim(), isDefault: true }
          : null,
    };
  }

  private fill(c: Customer): void {
    this.form.patchValue({
      customerName: c.customerName,
      customerTypeId: c.customerType.customerTypeId,
      mobileNumber: c.mobileNumber,
      alternateMobileNumber: c.alternateMobileNumber ?? '',
      whatsAppNumber: c.whatsAppNumber ?? '',
      email: c.email ?? '',
      companyName: c.companyName ?? '',
      gstin: c.gstin ?? '',
      panNumber: c.panNumber ?? '',
      billingAddressLine1: c.billingAddressLine1,
      billingAddressLine2: c.billingAddressLine2 ?? '',
      city: c.city,
      state: c.state,
      country: c.country,
      pinCode: c.pinCode,
      notes: c.notes ?? '',
    });
  }
}
