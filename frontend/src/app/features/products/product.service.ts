import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AssignmentInput, PagedResult, Product, ProductAttributeAssignment, ProductInput, ProductListItem, ProductSearch } from './product.models';

@Injectable({ providedIn: 'root' })
export class ProductService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/products`;

  search(criteria: ProductSearch): Observable<PagedResult<ProductListItem>> {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(criteria)) {
      if (value !== undefined && value !== null && value !== '') params = params.set(key, String(value));
    }
    return this.http.get<PagedResult<ProductListItem>>(this.baseUrl, { params });
  }

  get(productId: string): Observable<Product> {
    return this.http.get<Product>(`${this.baseUrl}/${productId}`);
  }

  create(input: ProductInput & { attributes?: AssignmentInput[] }): Observable<Product> {
    return this.http.post<Product>(this.baseUrl, input);
  }

  update(productId: string, input: ProductInput): Observable<Product> {
    return this.http.put<Product>(`${this.baseUrl}/${productId}`, input);
  }

  setActivation(productId: string, isActive: boolean): Observable<Product> {
    return this.http.put<Product>(`${this.baseUrl}/${productId}/activation`, { isActive });
  }

  /** Replaces the product's attributes with the given set. */
  setAttributes(productId: string, attributes: AssignmentInput[]): Observable<ProductAttributeAssignment[]> {
    return this.http.put<ProductAttributeAssignment[]>(`${this.baseUrl}/${productId}/attributes`, { attributes });
  }

  uploadImage(productId: string, file: File): Observable<Product> {
    const form = new FormData();
    form.append('file', file, file.name);
    return this.http.post<Product>(`${this.baseUrl}/${productId}/image`, form);
  }

  removeImage(productId: string): Observable<Product> {
    return this.http.delete<Product>(`${this.baseUrl}/${productId}/image`);
  }
}
