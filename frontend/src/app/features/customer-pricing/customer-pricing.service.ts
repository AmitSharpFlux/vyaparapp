import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { PagedResult } from '../products/product.models';
import {
  CustomerPriceInput,
  CustomerPricingHistoryEntry,
  CustomerSkuPrice,
  CustomerTypePrice,
  CustomerTypePriceInput,
  PriceListAssignments,
  ResolvedPrice,
} from './customer-pricing.models';

@Injectable({ providedIn: 'root' })
export class CustomerPricingService {
  private readonly http = inject(HttpClient);
  private readonly api = environment.apiBaseUrl;

  customerPrices(customerId: string, includeInactive = false): Observable<CustomerSkuPrice[]> {
    return this.http.get<CustomerSkuPrice[]>(`${this.api}/customers/${customerId}/sku-prices`, { params: { includeInactive } });
  }

  createCustomerPrice(customerId: string, input: CustomerPriceInput): Observable<CustomerSkuPrice> {
    return this.http.post<CustomerSkuPrice>(`${this.api}/customers/${customerId}/sku-prices`, input);
  }

  updateCustomerPrice(id: string, input: CustomerPriceInput): Observable<CustomerSkuPrice> {
    return this.http.put<CustomerSkuPrice>(`${this.api}/customer-sku-prices/${id}`, input);
  }

  setCustomerPriceActivation(id: string, isActive: boolean, reason: string): Observable<CustomerSkuPrice> {
    return this.http.put<CustomerSkuPrice>(`${this.api}/customer-sku-prices/${id}/activation`, { isActive, reason });
  }

  typePrices(customerTypeId?: string, includeInactive = false): Observable<CustomerTypePrice[]> {
    let params = new HttpParams().set('includeInactive', includeInactive);
    if (customerTypeId) params = params.set('customerTypeId', customerTypeId);
    return this.http.get<CustomerTypePrice[]>(`${this.api}/customer-type-prices`, { params });
  }

  createTypePrice(input: CustomerTypePriceInput): Observable<CustomerTypePrice> {
    return this.http.post<CustomerTypePrice>(`${this.api}/customer-type-prices`, input);
  }

  updateTypePrice(id: string, input: CustomerTypePriceInput): Observable<CustomerTypePrice> {
    return this.http.put<CustomerTypePrice>(`${this.api}/customer-type-prices/${id}`, input);
  }

  setTypePriceActivation(id: string, isActive: boolean, reason: string): Observable<CustomerTypePrice> {
    return this.http.put<CustomerTypePrice>(`${this.api}/customer-type-prices/${id}/activation`, { isActive, reason });
  }

  assignments(customerId: string): Observable<PriceListAssignments> {
    return this.http.get<PriceListAssignments>(`${this.api}/customers/${customerId}/price-list-assignments`);
  }

  assign(customerId: string, priceListId: string, effectiveFrom: string | null, effectiveTo: string | null, reason: string | null): Observable<PriceListAssignments> {
    return this.http.post<PriceListAssignments>(`${this.api}/customers/${customerId}/price-list-assignments`, { priceListId, effectiveFrom, effectiveTo, reason });
  }

  removeAssignment(customerId: string, reason: string, effectiveFrom: string | null): Observable<PriceListAssignments> {
    return this.http.post<PriceListAssignments>(`${this.api}/customers/${customerId}/price-list-assignments/remove`, { reason, effectiveFrom });
  }

  /** Final price(s) by priority; conflicts and missing prices come back as statuses, never as a guessed price. */
  resolve(customerId: string | null, lines: { productSkuId: string; quantity: number }[], pricingDate?: string | null): Observable<ResolvedPrice[]> {
    return this.http.post<ResolvedPrice[]>(`${this.api}/pricing/resolve-customer-price`, { customerId, lines, pricingDate });
  }

  history(criteria: { customerId?: string; customerTypeId?: string; productSkuId?: string; page?: number }): Observable<PagedResult<CustomerPricingHistoryEntry>> {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(criteria)) {
      if (value !== undefined && value !== null && value !== '') params = params.set(key, String(value));
    }
    return this.http.get<PagedResult<CustomerPricingHistoryEntry>>(`${this.api}/customer-pricing/history`, { params });
  }
}
