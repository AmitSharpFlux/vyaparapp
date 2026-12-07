import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { PagedResult } from './product.models';
import { PackagingInput, PackagingOption, ProductSku, QuantityCheck, SkuInput, SkuMatch } from './product-sku.models';

/** SKUs, packaging options and product selection. */
@Injectable({ providedIn: 'root' })
export class ProductSkuService {
  private readonly http = inject(HttpClient);
  private readonly api = environment.apiBaseUrl;

  listForProduct(productId: string): Observable<ProductSku[]> {
    return this.http.get<ProductSku[]>(`${this.api}/products/${productId}/skus`);
  }

  search(criteria: { search?: string; productId?: string; isActive?: boolean | null; page?: number; pageSize?: number }): Observable<PagedResult<ProductSku>> {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(criteria)) {
      if (value !== undefined && value !== null && value !== '') params = params.set(key, String(value));
    }
    return this.http.get<PagedResult<ProductSku>>(`${this.api}/product-skus`, { params });
  }

  get(skuId: string): Observable<ProductSku> {
    return this.http.get<ProductSku>(`${this.api}/product-skus/${skuId}`);
  }

  /** Exact SKU code or barcode, e.g. from a scanner. */
  lookup(code: string): Observable<ProductSku> {
    return this.http.get<ProductSku>(`${this.api}/product-skus/lookup`, { params: { code } });
  }

  /** Candidate SKUs for a free-text request; only exact codes/barcodes come back pre-selected. */
  match(query: string, includeInactive = false): Observable<SkuMatch> {
    return this.http.get<SkuMatch>(`${this.api}/product-skus/match`, { params: { query, includeInactive } });
  }

  create(productId: string, input: SkuInput): Observable<ProductSku> {
    return this.http.post<ProductSku>(`${this.api}/products/${productId}/skus`, input);
  }

  createMany(productId: string, items: SkuInput[]): Observable<ProductSku[]> {
    return this.http.post<ProductSku[]>(`${this.api}/products/${productId}/skus/bulk`, { items });
  }

  update(skuId: string, input: { skuCode: string; barcode: string | null; minOrderQuantity: number; maxOrderQuantity: number | null }): Observable<ProductSku> {
    return this.http.put<ProductSku>(`${this.api}/product-skus/${skuId}`, input);
  }

  setActivation(skuId: string, isActive: boolean): Observable<ProductSku> {
    return this.http.put<ProductSku>(`${this.api}/product-skus/${skuId}/activation`, { isActive });
  }

  generateCode(productId: string, productVariantId: string | null, productPackagingOptionId: string): Observable<{ skuCode: string }> {
    return this.http.post<{ skuCode: string }>(`${this.api}/products/${productId}/skus/generate-code`, { productVariantId, productPackagingOptionId });
  }

  checkQuantity(skuId: string, quantity: number): Observable<QuantityCheck> {
    return this.http.post<QuantityCheck>(`${this.api}/product-skus/${skuId}/quantity-check`, { quantity });
  }

  packaging(productId: string): Observable<PackagingOption[]> {
    return this.http.get<PackagingOption[]>(`${this.api}/products/${productId}/packaging`);
  }

  createPackaging(productId: string, input: PackagingInput): Observable<PackagingOption> {
    return this.http.post<PackagingOption>(`${this.api}/products/${productId}/packaging`, input);
  }

  updatePackaging(packagingOptionId: string, input: PackagingInput): Observable<PackagingOption> {
    return this.http.put<PackagingOption>(`${this.api}/product-packaging/${packagingOptionId}`, input);
  }

  setPackagingActivation(packagingOptionId: string, isActive: boolean): Observable<PackagingOption> {
    return this.http.put<PackagingOption>(`${this.api}/product-packaging/${packagingOptionId}/activation`, { isActive });
  }

  deletePackaging(packagingOptionId: string): Observable<void> {
    return this.http.delete<void>(`${this.api}/product-packaging/${packagingOptionId}`);
  }
}
