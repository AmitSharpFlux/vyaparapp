import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { CategorySearch, ProductCategory, ProductCategoryInput, ProductCategoryTreeNode } from './product-category.models';

@Injectable({ providedIn: 'root' })
export class ProductCategoryService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/product-categories`;

  /** Flat list in tree order. */
  list(criteria: CategorySearch = {}): Observable<ProductCategory[]> {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(criteria)) {
      if (value !== undefined && value !== null && value !== '') params = params.set(key, String(value));
    }
    return this.http.get<ProductCategory[]>(this.baseUrl, { params });
  }

  tree(includeInactive = false): Observable<ProductCategoryTreeNode[]> {
    return this.http.get<ProductCategoryTreeNode[]>(`${this.baseUrl}/tree`, { params: { includeInactive } });
  }

  get(categoryId: string): Observable<ProductCategory> {
    return this.http.get<ProductCategory>(`${this.baseUrl}/${categoryId}`);
  }

  create(input: ProductCategoryInput): Observable<ProductCategory> {
    return this.http.post<ProductCategory>(this.baseUrl, input);
  }

  update(categoryId: string, input: ProductCategoryInput): Observable<ProductCategory> {
    return this.http.put<ProductCategory>(`${this.baseUrl}/${categoryId}`, input);
  }

  setActivation(categoryId: string, isActive: boolean): Observable<{ category: ProductCategory; deactivatedCount: number }> {
    return this.http.put<{ category: ProductCategory; deactivatedCount: number }>(`${this.baseUrl}/${categoryId}/activation`, { isActive });
  }

  delete(categoryId: string): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${categoryId}`);
  }

  uploadImage(categoryId: string, file: File): Observable<ProductCategory> {
    const form = new FormData();
    form.append('file', file, file.name);
    return this.http.post<ProductCategory>(`${this.baseUrl}/${categoryId}/image`, form);
  }

  removeImage(categoryId: string): Observable<ProductCategory> {
    return this.http.delete<ProductCategory>(`${this.baseUrl}/${categoryId}/image`);
  }
}
