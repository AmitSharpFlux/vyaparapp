import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { ShopSettings, UpdateShopSettingsRequest } from './shop.models';

@Injectable({ providedIn: 'root' })
export class ShopSettingsService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/shops`;

  get(shopId: string): Observable<ShopSettings> {
    return this.http.get<ShopSettings>(`${this.baseUrl}/${shopId}/settings`);
  }

  update(shopId: string, settings: UpdateShopSettingsRequest): Observable<ShopSettings> {
    return this.http.put<ShopSettings>(`${this.baseUrl}/${shopId}/settings`, settings);
  }
}
