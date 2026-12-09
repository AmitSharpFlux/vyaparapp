import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter, Router, UrlTree } from '@angular/router';
import { firstValueFrom, Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { ResetPasswordComponent } from '../../features/auth/reset-password/reset-password.component';
import { VerifyEmailComponent } from '../../features/auth/verify-email/verify-email.component';
import { authenticationGuard } from '../guards/authentication.guard';
import { permissionGuard } from '../guards/permission.guard';
import { authenticationInterceptor } from '../interceptors/authentication.interceptor';
import { AuthenticationService } from './authentication.service';

const api = environment.apiBaseUrl;
const flush = () => new Promise((resolve) => setTimeout(resolve, 0));

/** A structurally valid (unsigned) JWT carrying the given claims. */
function token(claims: Record<string, string>): string {
  const encode = (value: object) => btoa(JSON.stringify(value)).replace(/=+$/, '').replace(/\+/g, '-').replace(/\//g, '_');
  return `${encode({ alg: 'none' })}.${encode(claims)}.signature`;
}

const session = (access: string) => ({ accessToken: access, expiresAt: '2099-01-01T00:00:00Z', tenants: [], activeTenantId: 't', activeShopId: 's' });

describe('Authentication', () => {
  let http: HttpTestingController;

  function configure(query: Record<string, string> = {}) {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([authenticationInterceptor])), provideHttpClientTesting(), provideRouter([]),
        { provide: ActivatedRoute, useValue: { snapshot: { queryParamMap: convertToParamMap(query) } } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
  }

  afterEach(() => {
    http.verify();
    sessionStorage.clear();
  });

  it('sends the access token and refreshes it once for requests that fail together', async () => {
    configure();
    const auth = TestBed.inject(AuthenticationService);
    auth.adoptSession(session(token({ tenant_id: 't', shop_id: 's', email: 'a@b.c' })));
    const client = TestBed.inject(HttpClient);
    const results: unknown[] = [];
    client.get(`${api}/orders`).subscribe((r) => results.push(r));
    client.get(`${api}/customers`).subscribe((r) => results.push(r));

    const first = http.match((r) => r.url.endsWith('/orders') || r.url.endsWith('/customers'));
    expect(first.length).toBe(2);
    expect(first[0].request.headers.get('Authorization')).toMatch(/^Bearer /);
    first.forEach((r) => r.flush(null, { status: 401, statusText: 'Unauthorized' }));

    // Both failures wait for one refresh (a second one would reuse the rotated cookie and be refused).
    const refresh = http.match(`${api}/auth/refresh`);
    expect(refresh.length).toBe(1);
    const renewed = token({ tenant_id: 't', shop_id: 's', email: 'a@b.c', v: '2' });
    refresh[0].flush(session(renewed));
    await flush();

    const retried = http.match((r) => r.url.endsWith('/orders') || r.url.endsWith('/customers'));
    expect(retried.length).toBe(2);
    retried.forEach((r) => {
      expect(r.request.headers.get('Authorization')).toBe(`Bearer ${renewed}`);
      r.flush({ ok: true });
    });
    expect(results.length).toBe(2);
    expect(sessionStorage.getItem('vyapar_access')).toBe(renewed);
  });

  it('signs out locally when the session cannot be refreshed', async () => {
    configure();
    const auth = TestBed.inject(AuthenticationService);
    auth.adoptSession(session(token({ tenant_id: 't' })));
    let failed = false;
    TestBed.inject(HttpClient).get(`${api}/orders`).subscribe({ error: () => (failed = true) });
    http.expectOne(`${api}/orders`).flush(null, { status: 401, statusText: 'Unauthorized' });
    http.expectOne(`${api}/auth/refresh`).flush(null, { status: 401, statusText: 'Unauthorized' });
    await flush();
    expect(failed).toBe(true);
    expect(auth.accessToken()).toBeNull();
    expect(sessionStorage.getItem('vyapar_access')).toBeNull();
  });

  it('keeps signed-out people and people without the permission away from protected screens', async () => {
    configure();
    const router = TestBed.inject(Router);
    const run = <T>(guard: () => T) => TestBed.runInInjectionContext(guard);
    const anonymous = run(() => authenticationGuard({} as never, {} as never)) as UrlTree;
    expect(router.serializeUrl(anonymous)).toBe('/auth/login');

    TestBed.inject(AuthenticationService).adoptSession(session(token({ tenant_id: 't' })));
    expect(run(() => authenticationGuard({} as never, {} as never))).toBe(true);

    const allowed = firstValueFrom(run(() => permissionGuard('orders.view', 'orders.create')({} as never, {} as never)) as Observable<unknown>);
    http.expectOne(`${api}/auth/permissions`).flush(['orders.create']);
    expect(await allowed).toBe(true);

    const denied = (await firstValueFrom(run(() => permissionGuard('payments.reverse')({} as never, {} as never)) as Observable<unknown>)) as UrlTree;
    expect(router.serializeUrl(denied)).toBe('/');
  });

  it('confirms an e-mail address from the link, and explains a bad link', async () => {
    configure({ token: 'verify-token' });
    const fixture = TestBed.createComponent(VerifyEmailComponent);
    fixture.detectChanges();
    const request = http.expectOne(`${api}/auth/verify-email`);
    expect(request.request.body).toEqual({ token: 'verify-token' });
    request.flush(null, { status: 204, statusText: 'No Content' });
    fixture.detectChanges();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('is confirmed');

    TestBed.resetTestingModule();
    configure({});
    const empty = TestBed.createComponent(VerifyEmailComponent);
    empty.detectChanges();
    expect((empty.nativeElement as HTMLElement).textContent).toContain('invalid or has expired');
  });

  it('resets the password from the link with confirmation and a clear error for expired links', async () => {
    configure({ token: 'reset-token' });
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const fixture = TestBed.createComponent(ResetPasswordComponent);
    fixture.detectChanges();
    const page = fixture.componentInstance;
    const element = fixture.nativeElement as HTMLElement;

    page.password = 'short';
    page.submit();
    fixture.detectChanges();
    expect(element.textContent).toContain('at least 10 characters');

    page.password = 'long-enough-1';
    page.confirm = 'different-one';
    page.submit();
    fixture.detectChanges();
    expect(element.textContent).toContain('do not match');

    page.confirm = 'long-enough-1';
    page.submit();
    const expired = http.expectOne(`${api}/auth/reset-password`);
    expect(expired.request.body).toEqual({ token: 'reset-token', newPassword: 'long-enough-1' });
    expired.flush({ title: 'Request rejected' }, { status: 400, statusText: 'Bad Request' });
    fixture.detectChanges();
    expect(element.textContent).toContain('invalid or has expired');

    page.submit();
    http.expectOne(`${api}/auth/reset-password`).flush(null, { status: 204, statusText: 'No Content' });
    expect(navigate).toHaveBeenCalledWith(['/auth/login'], { queryParams: { reset: 1 } });
  });
});
