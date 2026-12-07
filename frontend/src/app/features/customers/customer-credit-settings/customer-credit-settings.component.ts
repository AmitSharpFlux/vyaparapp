import { DecimalPipe } from '@angular/common';
import { Component, inject, input, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { applyServerErrors, errorMessage, twoDecimalsValidator } from '../../../shared/validation/form-validators';
import { CustomerCredit } from '../customer.models';
import { CustomerService } from '../customer.service';

/** UI sanity bound (₹10 crore) to catch typos like extra zeros; the API only enforces the column precision. */
export const MAX_CREDIT_LIMIT = 100_000_000;

/** Credit terms. Everyone with customer access can see them; only credit managers can change them or read the notes. */
@Component({
  selector: 'app-customer-credit-settings',
  imports: [ReactiveFormsModule, DecimalPipe],
  templateUrl: './customer-credit-settings.component.html',
})
export class CustomerCreditSettingsComponent implements OnInit {
  readonly customerId = input.required<string>();
  readonly initial = input.required<CustomerCredit>();
  readonly canManage = input(false);

  private readonly customers = inject(CustomerService);
  protected readonly credit = signal<CustomerCredit | null>(null);
  protected readonly editing = signal(false);
  protected readonly saving = signal(false);
  protected readonly message = signal<string | null>(null);

  protected readonly form = inject(FormBuilder).nonNullable.group({
    creditAllowed: [false],
    creditLimit: [0, [Validators.required, Validators.min(0), Validators.max(MAX_CREDIT_LIMIT), twoDecimalsValidator]],
    paymentDueDays: [0, [Validators.required, Validators.min(0), Validators.max(365), Validators.pattern(/^\d+$/)]],
    creditNotes: ['', Validators.maxLength(1000)],
  });

  ngOnInit(): void {
    this.credit.set(this.initial());
  }

  protected error(path: string, label: string): string | null {
    return errorMessage(this.form.get(path), label);
  }

  /** Allowing credit with a zero limit would be meaningless, so a positive limit is required. */
  protected limitNeeded(): boolean {
    const v = this.form.getRawValue();
    return v.creditAllowed && Number(v.creditLimit) <= 0 && this.form.controls.creditLimit.touched;
  }

  protected edit(): void {
    const c = this.credit()!;
    this.form.reset({ creditAllowed: c.creditAllowed, creditLimit: c.creditLimit, paymentDueDays: c.paymentDueDays, creditNotes: c.creditNotes ?? '' });
    this.message.set(null);
    this.editing.set(true);
  }

  protected save(): void {
    this.form.markAllAsTouched();
    if (this.form.invalid || this.limitNeeded()) return;
    const v = this.form.getRawValue();
    this.saving.set(true);
    this.customers
      .updateCredit(this.customerId(), {
        creditAllowed: v.creditAllowed,
        creditLimit: Number(v.creditLimit),
        paymentDueDays: Number(v.paymentDueDays),
        creditNotes: v.creditNotes.trim() || null,
      })
      .subscribe({
        next: (credit) => {
          this.credit.set(credit);
          this.saving.set(false);
          this.editing.set(false);
          this.message.set('Credit settings saved.');
        },
        error: (error) => {
          this.saving.set(false);
          this.message.set(applyServerErrors(this.form, error));
        },
      });
  }
}
