import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { PagedResult } from '../products/product.models';
import { PriceHistoryEntry, PriceResolution } from './pricing.models';

/** Price resolution (the price a SKU sells at) and price history. */
@Injectable({ providedIn: 'root' })
export class PricingService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/pricing`;

  /** Never returns a guessed price: SKUs without one come back with a status and no price. */
  resolve(productSkuIds: string[], priceListId?: string | null, asOfDate?: string | null): Observable<PriceResolution[]> {
    return this.http.post<PriceResolution[]>(`${this.baseUrl}/resolve`, { productSkuIds, priceListId, asOfDate });
  }

  history(criteria: { productSkuId?: string; priceListId?: string; page?: number; pageSize?: number }): Observable<PagedResult<PriceHistoryEntry>> {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(criteria)) {
      if (value !== undefined && value !== null && value !== '') params = params.set(key, String(value));
    }
    return this.http.get<PagedResult<PriceHistoryEntry>>(`${this.baseUrl}/history`, { params });
  }
}
