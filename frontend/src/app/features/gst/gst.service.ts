import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  GstCalculation,
  GstCalculationRequest,
  GstTaxRate,
  GstTaxRateInput,
  ProductTaxConfiguration,
  ProductTaxConfigurationInput,
} from './gst.models';

@Injectable({ providedIn: 'root' })
export class GstService {
  private readonly http = inject(HttpClient);
  private readonly base = `${environment.apiBaseUrl}/shops`;

  rates(shopId: string): Observable<GstTaxRate[]> {
    return this.http.get<GstTaxRate[]>(`${this.base}/${shopId}/gst/rates`);
  }

  createRate(shopId: string, input: GstTaxRateInput): Observable<GstTaxRate> {
    return this.http.post<GstTaxRate>(`${this.base}/${shopId}/gst/rates`, input);
  }

  updateRate(shopId: string, rateId: string, input: GstTaxRateInput): Observable<GstTaxRate> {
    return this.http.put<GstTaxRate>(`${this.base}/${shopId}/gst/rates/${rateId}`, input);
  }

  configurations(shopId: string, productId: string): Observable<ProductTaxConfiguration[]> {
    return this.http.get<ProductTaxConfiguration[]>(`${this.base}/${shopId}/gst/products/${productId}/configurations`);
  }

  saveConfiguration(shopId: string, productId: string, input: ProductTaxConfigurationInput): Observable<ProductTaxConfiguration> {
    return this.http.put<ProductTaxConfiguration>(`${this.base}/${shopId}/gst/products/${productId}/configurations`, input);
  }

  applicableConfiguration(shopId: string, productId: string, productSkuId: string, asOfDate?: string): Observable<ProductTaxConfiguration> {
    let params = new HttpParams().set('productSkuId', productSkuId);
    if (asOfDate) params = params.set('asOfDate', asOfDate);
    return this.http.get<ProductTaxConfiguration>(`${this.base}/${shopId}/gst/products/${productId}/applicable`, { params });
  }

  calculate(shopId: string, request: GstCalculationRequest): Observable<GstCalculation> {
    return this.http.post<GstCalculation>(`${this.base}/${shopId}/gst/calculations`, request);
  }
}
