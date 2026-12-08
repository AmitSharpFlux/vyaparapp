import { DecimalPipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, input, OnInit, output, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { catchError, of } from 'rxjs';
import { apiErrorMessage, Payment, PaymentMethod } from '../../billing/billing.models';
import { InvoiceService } from '../../billing/invoice.service';
import { PaymentService } from '../payment.service';
import { moneyValidator, todayIso } from '../payment-validators';

/**
 * Records a payment against one invoice. The amount defaults to the outstanding balance and may not exceed it:
 * money beyond what is due must be recorded as an explicit customer advance from the payment entry screen.
 */
@Component({
  selector: 'app-invoice-payment-form',
  imports: [DecimalPipe, ReactiveFormsModule],
  templateUrl: './invoice-payment-form.component.html',
})
export class InvoicePaymentFormComponent implements OnInit {
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly invoices = inject(InvoiceService);
  private readonly payments = inject(PaymentService);
  private readonly destroyRef = inject(DestroyRef);

  readonly invoiceId = input.required<string>();
  readonly outstanding = input.required<number>();
  readonly recorded = output<Payment>();
  readonly cancelled = output<void>();

  protected readonly methods = toSignal(this.payments.methods().pipe(catchError(() => of([] as PaymentMethod[]))), {
    initialValue: [] as PaymentMethod[],
  });
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly today = todayIso();
  protected readonly form = this.fb.group({
    paymentMethodId: ['', Validators.required],
    amount: [0, [Validators.required, moneyValidator]],
    paymentDate: [this.today, Validators.required],
    referenceNumber: ['', Validators.maxLength(100)],
    notes: ['', Validators.maxLength(1000)],
  });
  private readonly selectedMethodId = toSignal(this.form.controls.paymentMethodId.valueChanges, { initialValue: '' });
  protected readonly selectedMethod = computed(() => this.methods().find((x) => x.paymentMethodId === this.selectedMethodId()) ?? null);

  ngOnInit(): void {
    this.form.controls.amount.setValue(this.outstanding());
    this.form.controls.amount.addValidators(Validators.max(this.outstanding()));
  }

  protected submit(): void {
    const method = this.selectedMethod();
    const value = this.form.getRawValue();
    if (method?.requiresReference && !value.referenceNumber.trim()) {
      this.form.controls.referenceNumber.setErrors({ required: true });
    }
    if (this.form.invalid || this.busy()) {
      this.form.markAllAsTouched();
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    this.invoices
      .recordPayment(this.invoiceId(), {
        paymentMethodId: value.paymentMethodId,
        amount: Number(value.amount),
        paymentDate: value.paymentDate,
        referenceNumber: value.referenceNumber.trim() || null,
        notes: value.notes.trim() || null,
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (payment) => {
          this.busy.set(false);
          this.recorded.emit(payment);
        },
        error: (error: unknown) => {
          this.busy.set(false);
          this.error.set(apiErrorMessage(error, 'The payment could not be recorded.'));
        },
      });
  }

  protected invalid(name: keyof typeof this.form.controls): boolean {
    const control = this.form.controls[name];
    return control.invalid && (control.touched || control.dirty);
  }
}
