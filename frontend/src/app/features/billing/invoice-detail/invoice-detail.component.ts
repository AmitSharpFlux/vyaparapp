import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { InvoicePaymentFormComponent } from '../../payments/invoice-payment-form/invoice-payment-form.component';
import { PaymentService } from '../../payments/payment.service';
import {
  apiErrorMessage,
  BillingPermissions,
  Invoice,
  InvoicePaymentLine,
  PartySnapshot,
  paymentStatusBadge,
  paymentStatusLabel,
} from '../billing.models';
import { InvoiceService } from '../invoice.service';
import { saveBlob } from '../pdf-download';

@Component({
  selector: 'app-invoice-detail',
  imports: [DatePipe, DecimalPipe, ReactiveFormsModule, RouterLink, InvoicePaymentFormComponent],
  templateUrl: './invoice-detail.component.html',
})
export class InvoiceDetailComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly service = inject(InvoiceService);
  private readonly payments = inject(PaymentService);
  private readonly auth = inject(AuthenticationService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly permissions = BillingPermissions;
  protected readonly statusLabel = paymentStatusLabel;
  protected readonly statusBadge = paymentStatusBadge;
  protected readonly can = (code: string) => this.auth.hasPermission(code);

  protected readonly invoice = signal<Invoice | null>(null);
  protected readonly loading = signal(true);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly notice = signal<string | null>(null);
  protected readonly showPayment = signal(false);
  protected readonly cancelling = signal(false);
  protected readonly reversing = signal<InvoicePaymentLine | null>(null);
  protected readonly reason = this.fb.control('');

  protected readonly isCancelled = computed(() => this.invoice()?.status === 'cancelled');
  protected readonly canTakePayment = computed(() => {
    const invoice = this.invoice();
    return !!invoice && invoice.status === 'issued' && invoice.outstandingAmount > 0 && this.can(BillingPermissions.paymentsRecord);
  });
  protected readonly canReturn = computed(() => this.invoice()?.status === 'issued' && this.can('returns.create'));
  protected readonly intraState = computed(() => (this.invoice()?.igstAmount ?? 0) === 0);
  /** Active (not reversed) receipts, as printed on the invoice. */
  protected readonly activePayments = computed(() => this.invoice()?.payments.filter((x) => !x.isReversal && !x.isReversed) ?? []);

  constructor() {
    this.load();
  }

  protected load(): void {
    const id = this.route.snapshot.paramMap.get('invoiceId');
    if (!id) {
      this.loading.set(false);
      this.error.set('Invoice ID is missing.');
      return;
    }
    this.loading.set(true);
    this.error.set(null);
    this.service.get(id).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (invoice) => {
        this.invoice.set(invoice);
        this.loading.set(false);
      },
      error: (error: unknown) => {
        this.loading.set(false);
        this.error.set(apiErrorMessage(error, 'Invoice could not be loaded.'));
      },
    });
  }

  protected download(): void {
    const invoice = this.invoice();
    if (!invoice || this.busy()) return;
    this.busy.set(true);
    this.service.pdf(invoice.invoiceId, false).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (blob) => {
        this.busy.set(false);
        saveBlob(blob, `Invoice-${invoice.invoiceNumber.replace(/[^A-Za-z0-9_-]/g, '-')}.pdf`);
      },
      error: () => {
        this.busy.set(false);
        this.error.set('The PDF could not be generated. Try again.');
      },
    });
  }

  protected paymentRecorded(): void {
    this.showPayment.set(false);
    this.notice.set('Payment recorded.');
    this.load();
  }

  protected startCancel(): void {
    this.reason.setValue('');
    this.reversing.set(null);
    this.cancelling.set(true);
  }

  protected startReverse(line: InvoicePaymentLine): void {
    this.reason.setValue('');
    this.cancelling.set(false);
    this.reversing.set(line);
  }

  protected closeReasonPrompt(): void {
    this.cancelling.set(false);
    this.reversing.set(null);
  }

  protected confirmReasonAction(): void {
    const invoice = this.invoice();
    const reason = this.reason.value.trim();
    if (!invoice || this.busy()) return;
    if (!reason) {
      this.error.set('Enter a reason. It is kept in the audit trail.');
      return;
    }
    const line = this.reversing();
    const request: Observable<unknown> = line
      ? this.payments.reverseAllocation(line.paymentId, line.paymentAllocationId, reason)
      : this.service.cancel(invoice.invoiceId, reason);
    this.busy.set(true);
    this.error.set(null);
    request.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.busy.set(false);
        this.closeReasonPrompt();
        this.notice.set(line
          ? `Allocation from ${line.paymentNumber} reversed. The money stays on the payment as an advance until it is allocated again.`
          : 'Invoice cancelled.');
        this.load();
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.error.set(apiErrorMessage(error, 'The action could not be completed.'));
      },
    });
  }

  protected lines(party: PartySnapshot | null, keys: string[]): string[] {
    if (!party) return [];
    return keys.map((key) => party[key]).filter((value): value is string => !!value && value.trim().length > 0);
  }

  protected place(party: PartySnapshot, pinKey: string): string {
    return [party['city'], party['state'], party[pinKey]].filter((x) => !!x).join(', ');
  }
}
