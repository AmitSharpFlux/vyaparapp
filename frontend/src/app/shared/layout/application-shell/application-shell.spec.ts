import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { SwPush } from '@angular/service-worker';
import { of, Subject } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { ConnectivityService } from '../../../core/pwa/connectivity.service';
import { ApplicationShellComponent } from './application-shell.component';

describe('Application shell', () => {
  let permissions: Set<string>;
  let logout: ReturnType<typeof vi.fn>;
  let http: HttpTestingController;

  function create() {
    const fixture = TestBed.createComponent(ApplicationShellComponent);
    fixture.detectChanges();
    // Start-up requests (preferences, push config, shops, unread count) are not under test here.
    http.match(() => true).forEach((r) => r.flush(null));
    fixture.detectChanges();
    return { fixture, element: fixture.nativeElement as HTMLElement };
  }

  beforeEach(() => {
    permissions = new Set(['orders.view', 'orders.create']);
    logout = vi.fn().mockReturnValue(of(null));
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(), provideHttpClientTesting(), provideRouter([]),
        { provide: SwPush, useValue: { isEnabled: false, messages: new Subject(), notificationClicks: new Subject() } },
        {
          provide: AuthenticationService,
          useValue: {
            activeUserId: signal('u'), activeTenantId: signal('t'), activeShopId: signal('s'), activeEmail: signal('sales@shop.local'),
            session: signal(null), hasPermission: (code: string) => permissions.has(code), ensurePermissions: () => of(permissions),
            registerBeforeLogout: () => undefined, logout,
          },
        },
      ],
    });
    http = TestBed.inject(HttpTestingController);
  });

  it('shows only the sections the person may use, on the sidebar and the mobile bottom bar', () => {
    const { element } = create();
    const sidebar = element.querySelector('.sidebar')!.textContent!;
    expect(sidebar).toContain('Orders');
    expect(sidebar).toContain('Offline drafts');
    expect(sidebar).toContain('Settings');
    expect(sidebar).not.toContain('Invoices');
    expect(sidebar).not.toContain('Staff');
    const bottom = Array.from(element.querySelectorAll('.bottom-navigation a, .bottom-navigation button')).map((x) => x.textContent!.trim());
    expect(bottom).toEqual(['⌂Home', '▣Orders', '＋New order', '🔔Alerts', '☰More']);

    permissions.delete('orders.create');
    const again = create();
    expect(again.element.querySelector('.bottom-navigation')!.textContent).not.toContain('New order');
    expect(again.element.querySelector('.sidebar')!.textContent).not.toContain('Offline drafts');
  });

  it('opens the account menu and signs out', () => {
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const { fixture, element } = create();
    (element.querySelector('.profile-placeholder') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(element.querySelector('.profile-placeholder')!.textContent).toBe('SA');
    expect(element.querySelector('.account-menu')!.textContent).toContain('sales@shop.local');
    const signOut = Array.from(element.querySelectorAll('.account-menu button')).find((b) => b.textContent?.includes('Sign out')) as HTMLButtonElement;
    signOut.click();
    expect(logout).toHaveBeenCalled();
    expect(navigate).toHaveBeenCalledWith(['/auth/login']);
  });

  it('shows the connection state', () => {
    const { fixture, element } = create();
    expect(element.querySelector('.sidebar-footer')!.textContent).toContain('Online');
    TestBed.inject(ConnectivityService).reportUnreachable();
    fixture.detectChanges();
    expect(element.querySelector('.sidebar-footer')!.textContent).toContain('Offline');
    TestBed.inject(ConnectivityService).reportReachable();
    http.match(() => true).forEach((r) => r.flush(null));
  });
});
