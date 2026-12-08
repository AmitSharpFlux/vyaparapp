import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { toQueryParams } from '../billing/billing.models';
import {
  ApplyCreditResult,
  CreateReturnInput,
  CreditNote,
  CustomerCredit,
  DispositionInput,
  RefundInput,
  ReplacementInput,
  ReturnableInvoice,
  SalesReturn,
  SalesReturnListItem,
  SalesReturnPage,
  SalesReturnSearch,
  UpdateReturnInput,
} from './returns.models';

@Injectable({ providedIn: 'root' })
export class ReturnsService {
  private readonly http = inject(HttpClient);
  private readonly api = environment.apiBaseUrl;

  search(criteria: SalesReturnSearch): Observable<SalesReturnPage> {
    return this.http.get<SalesReturnPage>(`${this.api}/returns`, { params: toQueryParams(criteria) });
  }

  get(salesReturnId: string): Observable<SalesReturn> {
    return this.http.get<SalesReturn>(`${this.api}/returns/${salesReturnId}`);
  }

  /** The invoice's lines with what can still be returned on each. */
  returnable(invoiceId: string): Observable<ReturnableInvoice> {
    return this.http.get<ReturnableInvoice>(`${this.api}/invoices/${invoiceId}/returnable`);
  }

  forInvoice(invoiceId: string): Observable<SalesReturnListItem[]> {
    return this.http.get<SalesReturnListItem[]>(`${this.api}/invoices/${invoiceId}/returns`);
  }

  create(input: CreateReturnInput): Observable<SalesReturn> {
    return this.http.post<SalesReturn>(`${this.api}/returns`, input);
  }

  update(salesReturnId: string, input: UpdateReturnInput): Observable<SalesReturn> {
    return this.http.put<SalesReturn>(`${this.api}/returns/${salesReturnId}`, input);
  }

  submit(salesReturnId: string, remark: string | null = null): Observable<SalesReturn> {
    return this.http.post<SalesReturn>(`${this.api}/returns/${salesReturnId}/submit`, { remark });
  }

  approve(salesReturnId: string, remark: string | null, gstTreatment: string): Observable<SalesReturn> {
    return this.http.post<SalesReturn>(`${this.api}/returns/${salesReturnId}/approve`, { remark, gstTreatment });
  }

  reject(salesReturnId: string, reason: string): Observable<SalesReturn> {
    return this.http.post<SalesReturn>(`${this.api}/returns/${salesReturnId}/reject`, { reason });
  }

  cancel(salesReturnId: string, reason: string): Observable<SalesReturn> {
    return this.http.post<SalesReturn>(`${this.api}/returns/${salesReturnId}/cancel`, { reason });
  }

  refund(salesReturnId: string, input: RefundInput): Observable<SalesReturn> {
    return this.http.post<SalesReturn>(`${this.api}/returns/${salesReturnId}/refunds`, input);
  }

  issueCredit(salesReturnId: string, amount: number, remarks: string | null): Observable<SalesReturn> {
    return this.http.post<SalesReturn>(`${this.api}/returns/${salesReturnId}/customer-credit`, { amount, remarks });
  }

  replace(salesReturnId: string, input: ReplacementInput): Observable<SalesReturn> {
    return this.http.post<SalesReturn>(`${this.api}/returns/${salesReturnId}/replacements`, input);
  }

  recordDisposition(salesReturnId: string, input: DispositionInput): Observable<SalesReturn> {
    return this.http.post<SalesReturn>(`${this.api}/returns/${salesReturnId}/stock-dispositions`, input);
  }

  complete(salesReturnId: string, remark: string | null = null): Observable<SalesReturn> {
    return this.http.post<SalesReturn>(`${this.api}/returns/${salesReturnId}/complete`, { remark });
  }

  uploadAttachment(salesReturnId: string, file: File): Observable<SalesReturn> {
    const body = new FormData();
    body.append('file', file, file.name);
    return this.http.post<SalesReturn>(`${this.api}/returns/${salesReturnId}/attachments`, body);
  }

  attachment(salesReturnId: string, attachmentId: string): Observable<Blob> {
    return this.http.get(`${this.api}/returns/${salesReturnId}/attachments/${attachmentId}`, { responseType: 'blob' });
  }

  issueCreditNote(salesReturnId: string, creditNoteDate: string | null = null): Observable<CreditNote> {
    return this.http.post<CreditNote>(`${this.api}/returns/${salesReturnId}/credit-note`, { creditNoteDate });
  }

  creditNote(creditNoteId: string): Observable<CreditNote> {
    return this.http.get<CreditNote>(`${this.api}/credit-notes/${creditNoteId}`);
  }

  /** The PDF is fetched with the user's token (never publicly served) and shown from a blob URL. */
  creditNotePdf(creditNoteId: string, inline: boolean): Observable<Blob> {
    return this.http.get(`${this.api}/credit-notes/${creditNoteId}/pdf`, { params: { inline }, responseType: 'blob' });
  }

  customerCredit(customerId: string, page = 1, pageSize = 50): Observable<CustomerCredit> {
    return this.http.get<CustomerCredit>(`${this.api}/customers/${customerId}/store-credit`, { params: { page, pageSize } });
  }

  applyCredit(customerId: string, invoiceId: string, amount: number, remarks: string | null): Observable<ApplyCreditResult> {
    return this.http.post<ApplyCreditResult>(`${this.api}/customers/${customerId}/store-credit/apply`, { invoiceId, amount, remarks });
  }
}
