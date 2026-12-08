import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  CustomerBalance,
  CustomerBalancePage,
  CustomerPaymentSummary,
  OutstandingInvoicesPage,
  Payment,
  PaymentMethod,
  PaymentMethodInput,
  PaymentPage,
  PaymentSearch,
  RecordPaymentInput,
  toQueryParams,
} from '../billing/billing.models';

@Injectable({ providedIn: 'root' })
export class PaymentService {
  private readonly http = inject(HttpClient);
  private readonly api = environment.apiBaseUrl;

  search(criteria: PaymentSearch): Observable<PaymentPage> {
    return this.http.get<PaymentPage>(`${this.api}/payments`, { params: toQueryParams(criteria) });
  }

  get(paymentId: string): Observable<Payment> {
    return this.http.get<Payment>(`${this.api}/payments/${paymentId}`);
  }

  /** One receipt from a customer, split across invoices; any remainder is kept as an advance only when allowed. */
  record(input: RecordPaymentInput): Observable<Payment> {
    return this.http.post<Payment>(`${this.api}/payments`, input);
  }

  allocate(paymentId: string, invoiceId: string, amount: number): Observable<Payment> {
    return this.http.post<Payment>(`${this.api}/payments/${paymentId}/allocations`, { invoiceId, amount });
  }

  reverseAllocation(paymentId: string, allocationId: string, reason: string): Observable<Payment> {
    return this.http.post<Payment>(`${this.api}/payments/${paymentId}/allocations/${allocationId}/reverse`, { reason });
  }

  reverse(paymentId: string, reason: string): Observable<Payment> {
    return this.http.post<Payment>(`${this.api}/payments/${paymentId}/reverse`, { reason });
  }

  methods(includeInactive = false): Observable<PaymentMethod[]> {
    return this.http.get<PaymentMethod[]>(`${this.api}/payment-methods`, { params: { includeInactive } });
  }

  createMethod(input: PaymentMethodInput): Observable<PaymentMethod> {
    return this.http.post<PaymentMethod>(`${this.api}/payment-methods`, input);
  }

  updateMethod(paymentMethodId: string, input: PaymentMethodInput): Observable<PaymentMethod> {
    return this.http.put<PaymentMethod>(`${this.api}/payment-methods/${paymentMethodId}`, input);
  }

  outstandingInvoices(criteria: { customer?: string; customerId?: string; overdueOnly?: boolean; page?: number; pageSize?: number }): Observable<OutstandingInvoicesPage> {
    return this.http.get<OutstandingInvoicesPage>(`${this.api}/receivables/outstanding-invoices`, { params: toQueryParams(criteria) });
  }

  customerBalances(criteria: { customer?: string; outstandingOnly?: boolean; page?: number; pageSize?: number }): Observable<CustomerBalancePage> {
    return this.http.get<CustomerBalancePage>(`${this.api}/receivables/customers`, { params: toQueryParams(criteria) });
  }

  customerBalance(customerId: string): Observable<CustomerBalance> {
    return this.http.get<CustomerBalance>(`${this.api}/customers/${customerId}/outstanding`);
  }

  customerSummary(customerId: string): Observable<CustomerPaymentSummary> {
    return this.http.get<CustomerPaymentSummary>(`${this.api}/customers/${customerId}/payment-summary`);
  }
}
