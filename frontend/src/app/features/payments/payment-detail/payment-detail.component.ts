import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { apiErrorMessage, BillingPermissions, InvoiceListItem, Payment, PaymentAllocation } from '../../billing/billing.models';
import { InvoiceService } from '../../billing/invoice.service';
import { PaymentService } from '../payment.service';
import { moneyValidator } from '../payment-validators';

/** One receipt: where the money went, allocation of any advance, and reversals (which add records, never delete). */
@Component({
  selector: 'app-payment-detail',
  imports: [DatePipe, DecimalPipe, ReactiveFormsModule, RouterLink],
  templateUrl: './payment-detail.component.html',
})
export class PaymentDetailComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly service = inject(PaymentService);
  private readonly invoices = inject(InvoiceService);
  private readonly auth = inject(AuthenticationService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly permissions = BillingPermissions;
  protected readonly can = (code: string) => this.auth.hasPermission(code);
  protected readonly payment = signal<Payment | null>(null);
  protected readonly openInvoices = signal<InvoiceListItem[]>([]);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly notice = signal<string | null>(null);
  /** The allocation being reversed, or 'payment' for the whole payment. */
  protected readonly reversing = signal<PaymentAllocation | 'payment' | null>(null);
  protected readonly reason = this.fb.control('', [Validators.required, Validators.maxLength(1000)]);
  protected readonly allocateForm = this.fb.group({
    invoiceId: ['', Validators.required],
    amount: [0, [Validators.required, moneyValidator]],
  });

  protected readonly canAllocate = computed(() => {
    const payment = this.payment();
    return !!payment && payment.status === 'recorded' && payment.unallocatedAmount > 0 && this.can(BillingPermissions.paymentsRecord);
  });

  constructor() {
    this.load();
  }

  protected load(): void {
    const id = this.route.snapshot.paramMap.get('paymentId');
    if (!id) {
      this.error.set('Payment ID is missing.');
      return;
    }
    this.service.get(id).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (payment) => {
        this.payment.set(payment);
        if (payment.status === 'recorded' && payment.unallocatedAmount > 0) this.loadOpenInvoices(payment.customerId);
      },
      error: (error: unknown) => this.error.set(apiErrorMessage(error, 'Payment could not be loaded.')),
    });
  }

  protected selectInvoice(invoiceId: string): void {
    const payment = this.payment();
    const invoice = this.openInvoices().find((x) => x.invoiceId === invoiceId);
    if (payment && invoice) this.allocateForm.controls.amount.setValue(Math.min(payment.unallocatedAmount, invoice.outstandingAmount));
  }

  protected allocate(): void {
    const payment = this.payment();
    if (!payment || this.allocateForm.invalid || this.busy()) {
      this.allocateForm.markAllAsTouched();
      return;
    }
    const value = this.allocateForm.getRawValue();
    this.run(this.service.allocate(payment.paymentId, value.invoiceId, Number(value.amount)), 'Advance applied to the invoice.');
  }

  protected startReverse(target: PaymentAllocation | 'payment'): void {
    this.reason.reset('');
    this.reversing.set(target);
  }

  protected confirmReverse(): void {
    const payment = this.payment();
    const target = this.reversing();
    const reason = this.reason.value.trim();
    if (!payment || !target || this.busy()) return;
    if (!reason) {
      this.reason.markAsTouched();
      this.error.set('Enter a reason. It is kept with the reversal.');
      return;
    }
    this.run(
      target === 'payment'
        ? this.service.reverse(payment.paymentId, reason)
        : this.service.reverseAllocation(payment.paymentId, target.paymentAllocationId, reason),
      target === 'payment' ? 'Payment reversed. Invoice balances have been restored.' : 'Allocation reversed. The amount is back on the payment as an advance.',
    );
  }

  private run(request: ReturnType<PaymentService['get']>, message: string): void {
    this.busy.set(true);
    this.error.set(null);
    this.notice.set(null);
    request.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (payment) => {
        this.busy.set(false);
        this.reversing.set(null);
        this.payment.set(payment);
        this.notice.set(message);
        this.allocateForm.reset({ invoiceId: '', amount: 0 });
        if (payment.status === 'recorded' && payment.unallocatedAmount > 0) this.loadOpenInvoices(payment.customerId);
        else this.openInvoices.set([]);
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.error.set(apiErrorMessage(error, 'The action could not be completed.'));
      },
    });
  }

  private loadOpenInvoices(customerId: string): void {
    if (!this.can(BillingPermissions.invoicesView)) return;
    this.invoices
      .search({ customerId, page: 1, pageSize: 100 })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (page) => this.openInvoices.set(page.items.filter((x) => x.status === 'issued' && x.outstandingAmount > 0)),
        error: () => this.openInvoices.set([]),
      });
  }
}
