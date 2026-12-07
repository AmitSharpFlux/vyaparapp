import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { ProductAttribute, ProductAttributeInput } from './product.models';

@Injectable({ providedIn: 'root' })
export class ProductAttributeService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/product-attributes`;

  list(includeInactive = false): Observable<ProductAttribute[]> {
    return this.http.get<ProductAttribute[]>(this.baseUrl, { params: { includeInactive } });
  }

  get(attributeId: string): Observable<ProductAttribute> {
    return this.http.get<ProductAttribute>(`${this.baseUrl}/${attributeId}`);
  }

  create(input: ProductAttributeInput): Observable<ProductAttribute> {
    return this.http.post<ProductAttribute>(this.baseUrl, input);
  }

  update(attributeId: string, input: ProductAttributeInput): Observable<ProductAttribute> {
    return this.http.put<ProductAttribute>(`${this.baseUrl}/${attributeId}`, input);
  }

  setActivation(attributeId: string, isActive: boolean): Observable<ProductAttribute> {
    return this.http.put<ProductAttribute>(`${this.baseUrl}/${attributeId}/activation`, { isActive });
  }

  delete(attributeId: string): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${attributeId}`);
  }

  addValue(attributeId: string, value: string, displayOrder: number): Observable<ProductAttribute> {
    return this.http.post<ProductAttribute>(`${this.baseUrl}/${attributeId}/values`, { value, displayOrder, isActive: true });
  }

  updateValue(attributeId: string, valueId: string, value: string, displayOrder: number, isActive: boolean): Observable<ProductAttribute> {
    return this.http.put<ProductAttribute>(`${this.baseUrl}/${attributeId}/values/${valueId}`, { value, displayOrder, isActive });
  }

  deleteValue(attributeId: string, valueId: string): Observable<ProductAttribute> {
    return this.http.delete<ProductAttribute>(`${this.baseUrl}/${attributeId}/values/${valueId}`);
  }
}
