import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { ConversionResult, MeasurementUnit, UnitCategory, UnitConversion } from './product-sku.models';

@Injectable({ providedIn: 'root' })
export class UnitService {
  private readonly http = inject(HttpClient);
  private readonly api = environment.apiBaseUrl;

  list(includeInactive = false, category?: UnitCategory): Observable<MeasurementUnit[]> {
    let params = new HttpParams().set('includeInactive', includeInactive);
    if (category) params = params.set('category', category);
    return this.http.get<MeasurementUnit[]>(`${this.api}/units`, { params });
  }

  create(input: { unitCode: string; unitName: string; symbol: string; unitCategory: UnitCategory; allowsDecimal: boolean; displayOrder: number }): Observable<MeasurementUnit> {
    return this.http.post<MeasurementUnit>(`${this.api}/units`, input);
  }

  update(unitId: string, input: { unitName: string; symbol: string; allowsDecimal: boolean; displayOrder: number }): Observable<MeasurementUnit> {
    return this.http.put<MeasurementUnit>(`${this.api}/units/${unitId}`, input);
  }

  setActivation(unitId: string, isActive: boolean): Observable<MeasurementUnit> {
    return this.http.put<MeasurementUnit>(`${this.api}/units/${unitId}/activation`, { isActive });
  }

  conversions(category?: UnitCategory): Observable<UnitConversion[]> {
    const params = category ? new HttpParams().set('category', category) : undefined;
    return this.http.get<UnitConversion[]>(`${this.api}/unit-conversions`, { params });
  }

  addConversion(fromUnitId: string, toUnitId: string, factor: number): Observable<UnitConversion> {
    return this.http.post<UnitConversion>(`${this.api}/unit-conversions`, { fromUnitId, toUnitId, factor });
  }

  deleteConversion(conversionId: string): Observable<void> {
    return this.http.delete<void>(`${this.api}/unit-conversions/${conversionId}`);
  }

  convert(quantity: number, fromUnitId: string, toUnitId: string): Observable<ConversionResult> {
    const params = new HttpParams().set('quantity', quantity).set('fromUnitId', fromUnitId).set('toUnitId', toUnitId);
    return this.http.get<ConversionResult>(`${this.api}/unit-conversions/convert`, { params });
  }
}
