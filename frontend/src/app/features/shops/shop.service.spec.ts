import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { AuthenticationService } from '../../core/auth/authentication.service';
import { environment } from '../../../environments/environment';
import { ShopService } from './shop.service';

/** Builds an unsigned JWT-shaped token carrying the given claims (the client only reads claims). */
function token(claims: Record<string, string>): string {
  const encode = (value: object) => btoa(JSON.stringify(value)).replace(/=+$/, '').replace(/\+/g, '-').replace(/\//g, '_');
  return `${encode({ alg: 'none' })}.${encode(claims)}.signature`;
}

describe('ShopService', () => {
  let service: ShopService;
  let auth: AuthenticationService;
  let http: HttpTestingController;
  const base = `${environment.apiBaseUrl}/shops`;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(ShopService);
    auth = TestBed.inject(AuthenticationService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('adopts the session returned by first-time registration', () => {
    const accessToken = token({ tenant_id: 't-1', shop_id: 's-1' });
    service.registerFirstShop({} as never).subscribe();
    http.expectOne({ method: 'POST', url: `${base}/register` }).flush({
      shop: { shopId: 's-1' },
      session: { accessToken, expiresAt: '', tenants: [], activeTenantId: 't-1', activeShopId: 's-1' },
    });
    expect(auth.accessToken()).toBe(accessToken);
    expect(auth.activeTenantId()).toBe('t-1');
    expect(auth.activeShopId()).toBe('s-1');
  });

  it('switches the active shop using the token returned by select', () => {
    service.select('s-2').subscribe();
    http.expectOne({ method: 'POST', url: `${base}/s-2/select` }).flush({
      accessToken: token({ tenant_id: 't-1', shop_id: 's-2' }),
      expiresAt: '',
      tenants: [],
      activeTenantId: 't-1',
      activeShopId: 's-2',
    });
    expect(auth.activeShopId()).toBe('s-2');
  });

  it('uploads logos as multipart form data and lists inactive shops on request', () => {
    service.uploadLogo('s-1', new File([new Uint8Array([137, 80, 78, 71])], 'logo.png', { type: 'image/png' })).subscribe();
    const upload = http.expectOne(`${base}/s-1/logo`);
    expect(upload.request.body instanceof FormData).toBe(true);
    upload.flush({});

    service.list(true).subscribe();
    http.expectOne(`${base}?includeInactive=true`).flush([]);
  });

  it('caches reference data', () => {
    service.getReferenceData().subscribe();
    service.getReferenceData().subscribe();
    http.expectOne(`${base}/reference-data`).flush({});
  });
});
