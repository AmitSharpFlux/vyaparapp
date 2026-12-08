import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import {
  AGEING_LABELS,
  apiErrorMessage,
  BillingPermissions,
  CustomerPaymentSummary,
  paymentStatusBadge,
  paymentStatusLabel,
} from '../../billing/billing.models';
import { PaymentService } from '../payment.service';

/** One customer's account: balance, ageing, open invoices, recent payments and unapplied advances. */
@Component({
  selector: 'app-customer-payment-summary',
  imports: [DatePipe, DecimalPipe, RouterLink],
  templateUrl: './customer-payment-summary.component.html',
})
export class CustomerPaymentSummaryComponent {
  private readonly service = inject(PaymentService);
  private readonly auth = inject(AuthenticationService);

  protected readonly permissions = BillingPermissions;
  protected readonly can = (code: string) => this.auth.hasPermission(code);
  protected readonly ageingLabels = AGEING_LABELS;
  protected readonly statusLabel = paymentStatusLabel;
  protected readonly statusBadge = paymentStatusBadge;
  protected readonly summary = signal<CustomerPaymentSummary | null>(null);
  protected readonly error = signal<string | null>(null);

  constructor() {
    const customerId = inject(ActivatedRoute).snapshot.paramMap.get('customerId') ?? '';
    this.service.customerSummary(customerId).pipe(takeUntilDestroyed()).subscribe({
      next: (summary) => this.summary.set(summary),
      error: (error: unknown) => this.error.set(apiErrorMessage(error, 'The customer account could not be loaded.')),
    });
  }
}
