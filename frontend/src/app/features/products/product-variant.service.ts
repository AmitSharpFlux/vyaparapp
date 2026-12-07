import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { ProductVariant, VariantAttributeDefinition, VariantInput } from './product-sku.models';

@Injectable({ providedIn: 'root' })
export class ProductVariantService {
  private readonly http = inject(HttpClient);
  private readonly api = environment.apiBaseUrl;

  list(productId: string, includeInactive = true): Observable<ProductVariant[]> {
    return this.http.get<ProductVariant[]>(`${this.api}/products/${productId}/variants`, { params: { includeInactive } });
  }

  /** The product's attributes left open for variants, with allowed values. */
  attributes(productId: string): Observable<VariantAttributeDefinition[]> {
    return this.http.get<VariantAttributeDefinition[]>(`${this.api}/products/${productId}/variant-attributes`);
  }

  get(variantId: string): Observable<ProductVariant> {
    return this.http.get<ProductVariant>(`${this.api}/product-variants/${variantId}`);
  }

  create(productId: string, input: VariantInput): Observable<ProductVariant> {
    return this.http.post<ProductVariant>(`${this.api}/products/${productId}/variants`, input);
  }

  update(variantId: string, input: VariantInput): Observable<ProductVariant> {
    return this.http.put<ProductVariant>(`${this.api}/product-variants/${variantId}`, input);
  }

  setActivation(variantId: string, isActive: boolean): Observable<{ variant: ProductVariant; deactivatedSkuCount: number }> {
    return this.http.put<{ variant: ProductVariant; deactivatedSkuCount: number }>(`${this.api}/product-variants/${variantId}/activation`, { isActive });
  }
}
