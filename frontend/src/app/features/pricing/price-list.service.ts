import { HttpClient, HttpParams, HttpResponse } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { map, Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { DownloadedFile, fileNameFrom } from '../customers/customer.service';
import { BulkPreview, BulkRequest, PriceImportResult, PriceList, PriceListInput, SkuPriceRow, SkuPricesPage } from './pricing.models';

@Injectable({ providedIn: 'root' })
export class PriceListService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/price-lists`;

  list(criteria: { search?: string; isActive?: boolean | null; priceListType?: string } = {}): Observable<PriceList[]> {
    return this.http.get<PriceList[]>(this.baseUrl, { params: params(criteria) });
  }

  get(id: string): Observable<PriceList> {
    return this.http.get<PriceList>(`${this.baseUrl}/${id}`);
  }

  create(input: PriceListInput): Observable<PriceList> {
    return this.http.post<PriceList>(this.baseUrl, input);
  }

  update(id: string, input: PriceListInput): Observable<PriceList> {
    return this.http.put<PriceList>(`${this.baseUrl}/${id}`, input);
  }

  setActivation(id: string, isActive: boolean): Observable<PriceList> {
    return this.http.put<PriceList>(`${this.baseUrl}/${id}/activation`, { isActive });
  }

  setDefault(id: string): Observable<{ priceList: PriceList; replacedDefaults: string[] }> {
    return this.http.put<{ priceList: PriceList; replacedDefaults: string[] }>(`${this.baseUrl}/${id}/default`, {});
  }

  copy(id: string, input: { priceListName: string; priceListType?: string; adjustmentPercent?: number | null; roundTo?: number | null; effectiveFrom?: string | null }): Observable<{ priceList: PriceList; copiedPriceCount: number }> {
    return this.http.post<{ priceList: PriceList; copiedPriceCount: number }>(`${this.baseUrl}/${id}/copy`, input);
  }

  items(id: string, criteria: { search?: string; categoryId?: string; prices?: string; asOf?: string; page?: number; pageSize?: number }): Observable<SkuPricesPage> {
    return this.http.get<SkuPricesPage>(`${this.baseUrl}/${id}/items`, { params: params(criteria) });
  }

  setPrice(id: string, input: { productSkuId: string; sellingPrice: number; minSellingQuantity?: number | null; effectiveFrom?: string | null; reason?: string | null }): Observable<{ changed: boolean; price: SkuPriceRow }> {
    return this.http.put<{ changed: boolean; price: SkuPriceRow }>(`${this.baseUrl}/${id}/items`, input);
  }

  removePrice(id: string, productSkuId: string, reason: string, effectiveFrom?: string | null): Observable<SkuPriceRow> {
    return this.http.post<SkuPriceRow>(`${this.baseUrl}/${id}/items/${productSkuId}/remove`, { reason, effectiveFrom });
  }

  previewBulk(id: string, request: BulkRequest): Observable<BulkPreview> {
    return this.http.post<BulkPreview>(`${this.baseUrl}/${id}/bulk-updates/preview`, request);
  }

  applyBulk(id: string, request: BulkRequest): Observable<{ operationId: string; appliedCount: number; effectiveFrom: string }> {
    return this.http.post<{ operationId: string; appliedCount: number; effectiveFrom: string }>(`${this.baseUrl}/${id}/bulk-updates/apply`, request);
  }

  importPrices(id: string, file: File, commit: boolean, reason: string | null): Observable<PriceImportResult> {
    const form = new FormData();
    form.append('file', file, file.name);
    let query = new HttpParams().set('commit', commit);
    if (reason) query = query.set('reason', reason);
    return this.http.post<PriceImportResult>(`${this.baseUrl}/${id}/import`, form, { params: query });
  }

  template(format: 'csv' | 'xlsx'): Observable<DownloadedFile> {
    return this.download(`${this.baseUrl}/import/template`, new HttpParams().set('format', format), `price-import-template.${format}`);
  }

  exportPrices(id: string, format: 'csv' | 'xlsx', includeUnpriced: boolean): Observable<DownloadedFile> {
    return this.download(`${this.baseUrl}/${id}/export`, new HttpParams().set('format', format).set('includeUnpriced', includeUnpriced), `prices.${format}`);
  }

  private download(url: string, query: HttpParams, fallback: string): Observable<DownloadedFile> {
    return this.http.get(url, { params: query, observe: 'response', responseType: 'blob' }).pipe(
      map((response: HttpResponse<Blob>) => ({ blob: response.body ?? new Blob(), fileName: fileNameFrom(response.headers.get('Content-Disposition')) ?? fallback })),
    );
  }
}

function params(criteria: Record<string, unknown>): HttpParams {
  let result = new HttpParams();
  for (const [key, value] of Object.entries(criteria)) {
    if (value !== undefined && value !== null && value !== '') result = result.set(key, String(value));
  }
  return result;
}
