import { Component, inject, input, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { applyServerErrors, errorMessage, mobileValidator, pinCodeValidator } from '../../../shared/validation/form-validators';
import { CustomerAddress, CustomerAddressInput } from '../customer.models';
import { CustomerService } from '../customer.service';

/** Delivery addresses of one customer: add, edit, delete, and choose the default. */
@Component({
  selector: 'app-customer-addresses',
  imports: [ReactiveFormsModule],
  templateUrl: './customer-addresses.component.html',
})
export class CustomerAddressesComponent implements OnInit {
  readonly customerId = input.required<string>();
  readonly initial = input<CustomerAddress[]>([]);
  readonly canEdit = input(false);

  private readonly customers = inject(CustomerService);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly addresses = signal<CustomerAddress[]>([]);
  /** null: no editor open; 'new': adding; otherwise the id being edited. */
  protected readonly editing = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly message = signal<string | null>(null);

  protected readonly form = this.fb.group({
    label: ['', Validators.maxLength(50)],
    contactName: ['', Validators.maxLength(200)],
    contactPhone: ['', mobileValidator],
    addressLine1: ['', [Validators.required, Validators.maxLength(250)]],
    addressLine2: ['', Validators.maxLength(250)],
    landmark: ['', Validators.maxLength(150)],
    city: ['', [Validators.required, Validators.maxLength(100)]],
    state: ['', [Validators.required, Validators.maxLength(100)]],
    country: ['India', [Validators.required, Validators.maxLength(100)]],
    pinCode: ['', [Validators.required, pinCodeValidator]],
    isDefault: [false],
  });

  ngOnInit(): void {
    this.addresses.set(this.initial());
  }

  protected error(path: string, label: string): string | null {
    return errorMessage(this.form.get(path), label);
  }

  protected startAdd(): void {
    this.form.reset({ country: 'India', isDefault: this.addresses().length === 0 });
    this.message.set(null);
    this.editing.set('new');
  }

  protected startEdit(address: CustomerAddress): void {
    this.form.reset({
      label: address.label ?? '',
      contactName: address.contactName ?? '',
      contactPhone: address.contactPhone ?? '',
      addressLine1: address.addressLine1,
      addressLine2: address.addressLine2 ?? '',
      landmark: address.landmark ?? '',
      city: address.city,
      state: address.state,
      country: address.country,
      pinCode: address.pinCode,
      isDefault: address.isDefault,
    });
    this.message.set(null);
    this.editing.set(address.customerAddressId);
  }

  protected cancel(): void {
    this.editing.set(null);
  }

  protected save(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const v = this.form.getRawValue();
    const blank = (value: string) => value.trim() || null;
    const input: CustomerAddressInput = {
      ...v,
      label: blank(v.label),
      contactName: blank(v.contactName),
      contactPhone: blank(v.contactPhone),
      addressLine2: blank(v.addressLine2),
      landmark: blank(v.landmark),
    };
    const editing = this.editing();
    const request = editing === 'new' ? this.customers.addAddress(this.customerId(), input) : this.customers.updateAddress(this.customerId(), editing!, input);
    this.busy.set(true);
    request.subscribe({
      next: () => {
        this.editing.set(null);
        this.refresh('Address saved.');
      },
      error: (error) => {
        this.busy.set(false);
        this.message.set(applyServerErrors(this.form, error));
      },
    });
  }

  protected makeDefault(address: CustomerAddress): void {
    this.run(this.customers.setDefaultAddress(this.customerId(), address.customerAddressId), 'Default delivery address updated.');
  }

  protected remove(address: CustomerAddress): void {
    const name = address.label || address.addressLine1;
    if (!confirm(`Delete the delivery address "${name}"?`)) return;
    this.run(this.customers.deleteAddress(this.customerId(), address.customerAddressId), 'Address deleted.');
  }

  private run(request: ReturnType<CustomerService['addresses']>, done: string): void {
    this.busy.set(true);
    this.message.set(null);
    request.subscribe({
      next: (list) => {
        this.addresses.set(list);
        this.busy.set(false);
        this.message.set(done);
      },
      error: (error) => {
        this.busy.set(false);
        this.message.set(error?.error?.detail ?? 'The change could not be saved.');
      },
    });
  }

  private refresh(done: string): void {
    this.run(this.customers.addresses(this.customerId()), done);
  }
}
