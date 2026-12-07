import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable, shareReplay, tap } from 'rxjs';
import { AuthenticationService, AuthResponse } from '../../core/auth/authentication.service';
import { environment } from '../../../environments/environment';
import { Shop, ShopProfileInput, ShopReferenceData, ShopRegistrationResponse } from './shop.models';

@Injectable({ providedIn: 'root' })
export class ShopService {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthenticationService);
  private readonly baseUrl = `${environment.apiBaseUrl}/shops`;
  private referenceData$?: Observable<ShopReferenceData>;

  getReferenceData(): Observable<ShopReferenceData> {
    this.referenceData$ ??= this.http.get<ShopReferenceData>(`${this.baseUrl}/reference-data`).pipe(shareReplay(1));
    return this.referenceData$;
  }

  /** First-time registration: creates the business and its default shop, then adopts the returned session. */
  registerFirstShop(input: ShopProfileInput): Observable<ShopRegistrationResponse> {
    return this.http
      .post<ShopRegistrationResponse>(`${this.baseUrl}/register`, input, { withCredentials: true })
      .pipe(tap((result) => this.auth.adoptSession(result.session)));
  }

  /** Adds a shop to the current business. */
  create(input: ShopProfileInput): Observable<Shop> {
    return this.http.post<Shop>(this.baseUrl, input);
  }

  list(includeInactive = false): Observable<Shop[]> {
    return this.http.get<Shop[]>(this.baseUrl, { params: { includeInactive } });
  }

  getCurrent(): Observable<Shop> {
    return this.http.get<Shop>(`${this.baseUrl}/current`);
  }

  get(shopId: string): Observable<Shop> {
    return this.http.get<Shop>(`${this.baseUrl}/${shopId}`);
  }

  update(shopId: string, input: ShopProfileInput): Observable<Shop> {
    return this.http.put<Shop>(`${this.baseUrl}/${shopId}`, input);
  }

  uploadLogo(shopId: string, file: File): Observable<Shop> {
    const form = new FormData();
    form.append('file', file, file.name);
    return this.http.post<Shop>(`${this.baseUrl}/${shopId}/logo`, form);
  }

  removeLogo(shopId: string): Observable<Shop> {
    return this.http.delete<Shop>(`${this.baseUrl}/${shopId}/logo`);
  }

  setActivation(shopId: string, isActive: boolean): Observable<Shop> {
    return this.http.put<Shop>(`${this.baseUrl}/${shopId}/activation`, { isActive });
  }

  setDefault(shopId: string): Observable<Shop> {
    return this.http.put<Shop>(`${this.baseUrl}/${shopId}/default`, {});
  }

  /** Switches the active shop; the new access token scopes all later requests to it. */
  select(shopId: string): Observable<AuthResponse> {
    return this.http
      .post<AuthResponse>(`${this.baseUrl}/${shopId}/select`, {}, { withCredentials: true })
      .pipe(tap((session) => this.auth.adoptSession(session)));
  }
}
