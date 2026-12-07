import { HttpClient, HttpErrorResponse, HttpParams, HttpResponse } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { map, Observable, shareReplay } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  Customer,
  CustomerAddress,
  CustomerAddressInput,
  CustomerCredit,
  CustomerCreditInput,
  CustomerImportResult,
  CustomerInput,
  CustomerListItem,
  CustomerSearch,
  CustomerType,
  DuplicateHandling,
  DuplicateProbe,
  PagedResult,
  PossibleDuplicate,
  TabularFormat,
} from './customer.models';

/** A downloaded file and the name the server suggested for it. */
export interface DownloadedFile {
  blob: Blob;
  fileName: string;
}

@Injectable({ providedIn: 'root' })
export class CustomerService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/customers`;
  private types$?: Observable<CustomerType[]>;

  types(): Observable<CustomerType[]> {
    this.types$ ??= this.http.get<CustomerType[]>(`${this.baseUrl}/types`).pipe(shareReplay(1));
    return this.types$;
  }

  search(criteria: CustomerSearch): Observable<PagedResult<CustomerListItem>> {
    return this.http.get<PagedResult<CustomerListItem>>(this.baseUrl, { params: toParams(criteria) });
  }

  get(customerId: string): Observable<Customer> {
    return this.http.get<Customer>(`${this.baseUrl}/${customerId}`);
  }

  create(input: CustomerInput): Observable<Customer> {
    return this.http.post<Customer>(this.baseUrl, input);
  }

  update(customerId: string, input: CustomerInput): Observable<Customer> {
    return this.http.put<Customer>(`${this.baseUrl}/${customerId}`, input);
  }

  setActivation(customerId: string, isActive: boolean): Observable<Customer> {
    return this.http.put<Customer>(`${this.baseUrl}/${customerId}/activation`, { isActive });
  }

  checkDuplicates(probe: DuplicateProbe, excludeCustomerId?: string): Observable<PossibleDuplicate[]> {
    return this.http.post<PossibleDuplicate[]>(`${this.baseUrl}/duplicates/check`, { ...probe, excludeCustomerId });
  }

  linkToCurrentShop(customerId: string): Observable<Customer> {
    return this.http.post<Customer>(`${this.baseUrl}/${customerId}/link-current-shop`, {});
  }

  addresses(customerId: string): Observable<CustomerAddress[]> {
    return this.http.get<CustomerAddress[]>(`${this.baseUrl}/${customerId}/addresses`);
  }

  addAddress(customerId: string, input: CustomerAddressInput): Observable<CustomerAddress> {
    return this.http.post<CustomerAddress>(`${this.baseUrl}/${customerId}/addresses`, input);
  }

  updateAddress(customerId: string, addressId: string, input: CustomerAddressInput): Observable<CustomerAddress> {
    return this.http.put<CustomerAddress>(`${this.baseUrl}/${customerId}/addresses/${addressId}`, input);
  }

  setDefaultAddress(customerId: string, addressId: string): Observable<CustomerAddress[]> {
    return this.http.put<CustomerAddress[]>(`${this.baseUrl}/${customerId}/addresses/${addressId}/default`, {});
  }

  deleteAddress(customerId: string, addressId: string): Observable<CustomerAddress[]> {
    return this.http.delete<CustomerAddress[]>(`${this.baseUrl}/${customerId}/addresses/${addressId}`);
  }

  credit(customerId: string): Observable<CustomerCredit> {
    return this.http.get<CustomerCredit>(`${this.baseUrl}/${customerId}/credit`);
  }

  updateCredit(customerId: string, input: CustomerCreditInput): Observable<CustomerCredit> {
    return this.http.put<CustomerCredit>(`${this.baseUrl}/${customerId}/credit`, input);
  }

  downloadTemplate(format: TabularFormat): Observable<DownloadedFile> {
    return this.download(`${this.baseUrl}/import/template`, new HttpParams().set('format', format), `customer-import-template.${format}`);
  }

  exportCustomers(format: TabularFormat, criteria: CustomerSearch): Observable<DownloadedFile> {
    const params = toParams({ ...criteria, page: undefined, pageSize: undefined }).set('format', format);
    return this.download(`${this.baseUrl}/export`, params, `customers.${format}`);
  }

  /** Validates the file; with commit=true also imports it, but only when no row has errors. */
  importCustomers(file: File, commit: boolean, duplicateHandling: DuplicateHandling): Observable<CustomerImportResult> {
    const form = new FormData();
    form.append('file', file, file.name);
    return this.http.post<CustomerImportResult>(`${this.baseUrl}/import`, form, {
      params: new HttpParams().set('commit', commit).set('duplicateHandling', duplicateHandling),
    });
  }

  private download(url: string, params: HttpParams, fallbackName: string): Observable<DownloadedFile> {
    return this.http.get(url, { params, observe: 'response', responseType: 'blob' }).pipe(
      map((response: HttpResponse<Blob>) => ({
        blob: response.body ?? new Blob(),
        fileName: fileNameFrom(response.headers.get('Content-Disposition')) ?? fallbackName,
      })),
    );
  }
}

/** Duplicate warnings come back as 409 with code "possible_duplicate" and the matches in "details". */
export function possibleDuplicatesFrom(error: unknown): PossibleDuplicate[] | null {
  if (!(error instanceof HttpErrorResponse) || error.status !== 409) return null;
  const body = error.error as { code?: string; details?: PossibleDuplicate[] } | null;
  return body?.code === 'possible_duplicate' ? (body.details ?? []) : null;
}

/** Saves a downloaded blob through a temporary link. */
export function saveFile(file: DownloadedFile): void {
  const url = URL.createObjectURL(file.blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = file.fileName;
  link.click();
  setTimeout(() => URL.revokeObjectURL(url), 0);
}

export function fileNameFrom(disposition: string | null): string | null {
  if (!disposition) return null;
  const encoded = /filename\*=UTF-8''([^;]+)/i.exec(disposition);
  if (encoded) return decodeURIComponent(encoded[1]);
  const plain = /filename="?([^";]+)"?/i.exec(disposition);
  return plain ? plain[1] : null;
}

function toParams(criteria: CustomerSearch): HttpParams {
  let params = new HttpParams();
  for (const [key, value] of Object.entries(criteria)) {
    if (value !== undefined && value !== null && value !== '') params = params.set(key, String(value));
  }
  return params;
}
