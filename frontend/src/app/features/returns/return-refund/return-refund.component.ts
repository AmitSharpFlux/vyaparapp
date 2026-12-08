import { DecimalPipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { catchError, of } from 'rxjs';
import { apiErrorMessage, PaymentMethod } from '../../billing/billing.models';
import { PaymentService } from '../../payments/payment.service';
import { moneyValidator, todayIso } from '../../payments/payment-validators';
import { SalesReturn } from '../returns.models';
import { ReturnsService } from '../returns.service';

/**
 * Refund processing for an approved return: amount, method (cash, UPI, bank transfer or any shop method), reference,
 * date and remarks. The amount is limited to the unsettled return value and to what was paid on the invoice.
 */
@Component({
  selector: 'app-return-refund',
  imports: [DecimalPipe, ReactiveFormsModule, RouterLink],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">Sales return</p>
        <h1>Refund {{ current()?.returnNumber }}</h1>
        <p>Money paid back to the customer. The credit note is issued automatically with the first refund.</p>
      </div>
      <div class="ui-actions"><a class="ui-btn ui-btn-secondary" [routerLink]="['/returns', salesReturnId]">Back to return</a></div>
    </header>
    @if (error()) { <p class="ui-alert" role="alert">{{ error() }}</p> }
    @if (current(); as r) {
      <section class="ui-card">
        <dl class="ui-figures">
          <div><dt>Return value</dt><dd>₹{{ r.totalAmount | number: '1.2-2' }}</dd></div>
          <div><dt>Already settled</dt><dd>₹{{ r.resolvedAmount | number: '1.2-2' }}</dd></div>
          <div><dt>Paid on invoice {{ r.invoiceNumber }}</dt><dd>₹{{ r.invoiceAmountPaid | number: '1.2-2' }}</dd></div>
          <div class="ui-figure-due"><dt>Refundable now</dt><dd>₹{{ r.refundableAmount | number: '1.2-2' }}</dd></div>
        </dl>
        @if (r.refundableAmount <= 0) {
          <p class="ui-alert" role="status">Nothing can be refunded: the invoice has no unrefunded payment, or the return is settled. Issue customer credit instead.</p>
        } @else {
          <form [formGroup]="form" (ngSubmit)="submit(r)" class="ui-form-grid" novalidate>
            <label class="ui-field">Amount
              <input type="number" formControlName="amount" step="0.01" [max]="r.refundableAmount" [class.ui-invalid]="invalid('amount')" />
              @if (invalid('amount')) { <span class="ui-error">Enter an amount up to {{ r.refundableAmount | number: '1.2-2' }}.</span> }
            </label>
            <label class="ui-field">Method
              <select formControlName="paymentMethodId" [class.ui-invalid]="invalid('paymentMethodId')">
                <option value="">Select…</option>
                @for (method of methods(); track method.paymentMethodId) { <option [value]="method.paymentMethodId">{{ method.methodName }}</option> }
              </select>
            </label>
            <label class="ui-field">Refund date<input type="date" formControlName="refundDate" [max]="today" /></label>
            <label class="ui-field">Reference{{ selectedMethod()?.requiresReference ? ' (required)' : '' }}
              <input formControlName="referenceNumber" maxlength="100" [class.ui-invalid]="invalid('referenceNumber')" />
            </label>
            <label class="ui-field ui-span-all">Remarks<input formControlName="remarks" maxlength="1000" /></label>
            <div class="ui-actions ui-span-all"><button class="ui-btn" type="submit" [disabled]="busy()">Record refund</button></div>
          </form>
        }
      </section>
    }
  `,
})
export class ReturnRefundComponent {
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly service = inject(ReturnsService);
  private readonly payments = inject(PaymentService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly salesReturnId = inject(ActivatedRoute).snapshot.paramMap.get('salesReturnId') ?? '';
  protected readonly today = todayIso();

  protected readonly current = signal<SalesReturn | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly methods = toSignal(this.payments.methods().pipe(catchError(() => of([] as PaymentMethod[]))), {
    initialValue: [] as PaymentMethod[],
  });
  protected readonly form = this.fb.group({
    amount: [0, [Validators.required, moneyValidator]],
    paymentMethodId: ['', Validators.required],
    refundDate: [this.today, Validators.required],
    referenceNumber: ['', Validators.maxLength(100)],
    remarks: ['', Validators.maxLength(1000)],
  });
  private readonly methodId = toSignal(this.form.controls.paymentMethodId.valueChanges, { initialValue: '' });
  protected readonly selectedMethod = computed(() => this.methods().find((x) => x.paymentMethodId === this.methodId()) ?? null);

  constructor() {
    this.service.get(this.salesReturnId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (value) => {
        this.current.set(value);
        this.form.controls.amount.setValue(value.refundableAmount);
        this.form.controls.amount.addValidators(Validators.max(value.refundableAmount));
        this.form.controls.amount.updateValueAndValidity();
      },
      error: (error: unknown) => this.error.set(apiErrorMessage(error, 'The return could not be loaded.')),
    });
  }

  protected submit(r: SalesReturn): void {
    const value = this.form.getRawValue();
    if (this.selectedMethod()?.requiresReference && !value.referenceNumber.trim()) {
      this.form.controls.referenceNumber.setErrors({ required: true });
    }
    if (this.form.invalid || this.busy()) {
      this.form.markAllAsTouched();
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    this.service
      .refund(r.salesReturnId, {
        amount: Number(value.amount),
        paymentMethodId: value.paymentMethodId,
        refundDate: value.refundDate,
        referenceNumber: value.referenceNumber.trim() || null,
        remarks: value.remarks.trim() || null,
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.busy.set(false);
          void this.router.navigate(['/returns', r.salesReturnId]);
        },
        error: (error: unknown) => {
          this.busy.set(false);
          this.error.set(apiErrorMessage(error, 'The refund could not be recorded.'));
        },
      });
  }

  protected invalid(name: keyof typeof this.form.controls): boolean {
    const control = this.form.controls[name];
    return control.invalid && (control.touched || control.dirty);
  }
}
