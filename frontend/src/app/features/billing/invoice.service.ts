import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  GenerateInvoiceInput,
  Invoice,
  InvoiceableOrder,
  InvoiceListItem,
  InvoiceNumbering,
  InvoiceNumberingInput,
  InvoicePage,
  InvoicePaymentInput,
  InvoiceSearch,
  Payment,
  toQueryParams,
} from './billing.models';

@Injectable({ providedIn: 'root' })
export class InvoiceService {
  private readonly http = inject(HttpClient);
  private readonly api = environment.apiBaseUrl;

  search(criteria: InvoiceSearch): Observable<InvoicePage> {
    return this.http.get<InvoicePage>(`${this.api}/invoices`, { params: toQueryParams(criteria) });
  }

  get(invoiceId: string): Observable<Invoice> {
    return this.http.get<Invoice>(`${this.api}/invoices/${invoiceId}`);
  }

  /** What an order can be billed for right now, with any invoices it already has. */
  invoiceable(orderId: string): Observable<InvoiceableOrder> {
    return this.http.get<InvoiceableOrder>(`${this.api}/orders/${orderId}/invoiceable`);
  }

  forOrder(orderId: string): Observable<InvoiceListItem[]> {
    return this.http.get<InvoiceListItem[]>(`${this.api}/orders/${orderId}/invoices`);
  }

  /** Normal orders are invoiced in full; bulk orders are invoiced by recorded fulfilled quantity. */
  generate(orderId: string, bulkOrder: boolean, input: GenerateInvoiceInput): Observable<Invoice> {
    const { fulfillmentIds, ...common } = input;
    return bulkOrder
      ? this.http.post<Invoice>(`${this.api}/bulk-orders/${orderId}/invoices`, { ...common, fulfillmentIds: fulfillmentIds ?? null })
      : this.http.post<Invoice>(`${this.api}/orders/${orderId}/invoices`, common);
  }

  cancel(invoiceId: string, reason: string): Observable<Invoice> {
    return this.http.post<Invoice>(`${this.api}/invoices/${invoiceId}/cancel`, { reason });
  }

  recordPayment(invoiceId: string, input: InvoicePaymentInput): Observable<Payment> {
    return this.http.post<Payment>(`${this.api}/invoices/${invoiceId}/payments`, input);
  }

  /** The PDF is fetched with the user's token (it is never publicly served) and shown from a blob URL. */
  pdf(invoiceId: string, inline: boolean): Observable<Blob> {
    return this.http.get(`${this.api}/invoices/${invoiceId}/pdf`, { params: { inline }, responseType: 'blob' });
  }

  numbering(): Observable<InvoiceNumbering> {
    return this.http.get<InvoiceNumbering>(`${this.api}/invoice-numbering`);
  }

  updateNumbering(input: InvoiceNumberingInput): Observable<InvoiceNumbering> {
    return this.http.put<InvoiceNumbering>(`${this.api}/invoice-numbering`, input);
  }

  resetSequence(nextNumber: number, reason: string, financialYear: string | null = null): Observable<InvoiceNumbering> {
    return this.http.post<InvoiceNumbering>(`${this.api}/invoice-numbering/reset`, { nextNumber, reason, financialYear });
  }
}
