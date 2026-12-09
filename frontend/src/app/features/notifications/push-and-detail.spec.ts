import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { SwPush, SwUpdate } from '@angular/service-worker';
import { Subject } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AuthenticationService } from '../../core/auth/authentication.service';
import { TranslationService } from '../../core/i18n/translation.service';
import { SettingsComponent } from '../settings/settings.component';
import { AnnouncementFormComponent } from './announcement-form.component';
import { NotificationDetailComponent } from './notification-detail.component';
import { sanitizeNotification } from './notifications.service';
import { PUSH_TOKEN_PROVIDER, PushNotificationService, sanitizeLink } from './push-notification.service';

const api = environment.apiBaseUrl;
const flush = () => new Promise((resolve) => setTimeout(resolve, 0));
const config = {
  enabled: true, provider: 'Fcm', vapidKey: 'BKey',
  firebase: { apiKey: 'k', authDomain: null, projectId: 'p', messagingSenderId: '1', appId: 'a' },
};

describe('Push and notification details', () => {
  let http: HttpTestingController;
  let messages: Subject<object>;
  let tokens: { getToken: ReturnType<typeof vi.fn>; deleteToken: ReturnType<typeof vi.fn> };
  let beforeLogout: (() => unknown)[];
  const permissions = new Set<string>();

  beforeEach(() => {
    localStorage.clear();
    permissions.clear();
    beforeLogout = [];
    messages = new Subject<object>();
    tokens = { getToken: vi.fn().mockResolvedValue('fcm-token-1234567890'), deleteToken: vi.fn().mockResolvedValue(undefined) };
    Object.defineProperty(window, 'PushManager', { configurable: true, value: class {} });
    Object.defineProperty(window, 'Notification', {
      configurable: true,
      value: Object.assign(class {}, { permission: 'default', requestPermission: vi.fn().mockResolvedValue('granted') }),
    });
    Object.defineProperty(navigator, 'serviceWorker', { configurable: true, value: { getRegistration: vi.fn().mockResolvedValue({ scope: '/' }) } });
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(), provideHttpClientTesting(), provideRouter([]),
        { provide: SwPush, useValue: { isEnabled: true, messages, notificationClicks: new Subject() } },
        { provide: SwUpdate, useValue: { isEnabled: false, versionUpdates: new Subject(), unrecoverable: new Subject() } },
        { provide: PUSH_TOKEN_PROVIDER, useValue: tokens },
        {
          provide: AuthenticationService,
          useValue: {
            activeUserId: signal('user-1'), activeTenantId: signal('t'), activeShopId: signal('s'),
            hasPermission: (code: string) => permissions.has(code),
            registerBeforeLogout: (step: () => unknown) => beforeLogout.push(step),
          },
        },
      ],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('registers this device for push and removes the registration before sign-out', async () => {
    const push = TestBed.inject(PushNotificationService);
    const init = push.init();
    http.expectOne(`${api}/notifications/push-config`).flush(config);
    expect(await init).toBe('off');

    const enabling = push.enable();
    await flush();
    await flush();
    const register = http.expectOne(`${api}/notifications/push-subscriptions`);
    expect(register.request.method).toBe('POST');
    expect(register.request.body).toEqual({ token: 'fcm-token-1234567890' });
    register.flush({ registered: true, devices: 1 });
    expect(await enabling).toBe('on');
    expect(tokens.getToken).toHaveBeenCalledWith(config.firebase, 'BKey', { scope: '/' });

    // Sign-out runs the registered step: the server forgets this device first.
    expect(beforeLogout.length).toBe(1);
    let done = false;
    (beforeLogout[0]() as { subscribe(o: object): void }).subscribe({ complete: () => (done = true) });
    await flush();
    const remove = http.expectOne(`${api}/notifications/push-subscriptions`);
    expect(remove.request.method).toBe('DELETE');
    expect(remove.request.body).toEqual({ token: 'fcm-token-1234567890' });
    remove.flush({ registered: false, devices: 0 });
    await flush();
    expect(done).toBe(true);
    expect(tokens.deleteToken).toHaveBeenCalled();
    expect(push.state()).toBe('off');
  });

  it('reports push as unavailable when the server has no push configuration or permission is denied', async () => {
    const push = TestBed.inject(PushNotificationService);
    let init = push.init();
    http.expectOne(`${api}/notifications/push-config`).flush({ enabled: false, provider: 'None', firebase: null, vapidKey: null });
    expect(await init).toBe('unconfigured');

    (window.Notification as unknown as { permission: string }).permission = 'denied';
    init = push.init();
    http.expectOne(`${api}/notifications/push-config`).flush(config);
    expect(await init).toBe('denied');
  });

  it('turns an incoming push into an in-app message with a safe link only', async () => {
    const push = TestBed.inject(PushNotificationService);
    const init = push.init();
    http.expectOne(`${api}/notifications/push-config`).flush(config);
    await init;
    messages.next({ notification: { title: 'Payment PAY-1 received', body: '₹250.00 from Asha', data: { onActionClick: { default: { url: '/payments/p1' } } } } });
    expect(push.incoming()).toEqual({ title: 'Payment PAY-1 received', body: '₹250.00 from Asha', link: '/payments/p1' });
    messages.next({ notification: { title: 'Phish', body: '', data: { onActionClick: { default: { url: 'https://evil.example' } } } } });
    expect(push.incoming()?.link).toBeNull();
    expect(sanitizeLink('//evil.example')).toBeNull();
  });

  it('drops malformed notifications and external links from server responses', () => {
    expect(sanitizeNotification({ notificationId: 'n', title: 'T', createdAt: 'x', link: 'https://evil.example' })?.link).toBeNull();
    expect(sanitizeNotification({ notificationId: 'n', title: 'T', createdAt: 'x', link: '/orders/1' })?.link).toBe('/orders/1');
    expect(sanitizeNotification({ title: 'no id' })).toBeNull();
    expect(sanitizeNotification('nonsense')).toBeNull();
  });

  it('shows a notification’s details and marks it read', () => {
    const fixture = TestBed.createComponent(NotificationDetailComponent);
    fixture.componentRef.setInput('notificationId', 'n1');
    fixture.detectChanges();
    http.expectOne(`${api}/notifications/n1`).flush({
      notificationId: 'n1', category: 'announcement', title: 'Holiday', body: 'Closed on Monday.', link: '/price-lists', createdAt: '2026-12-09T05:00:00Z', readAt: null,
    });
    const read = http.expectOne(`${api}/notifications/n1/read`);
    expect(read.request.method).toBe('POST');
    read.flush({ notificationId: 'n1', category: 'announcement', title: 'Holiday', body: 'Closed on Monday.', link: '/price-lists', createdAt: '2026-12-09T05:00:00Z', readAt: '2026-12-09T06:00:00Z' });
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    expect(element.querySelector('h1')!.textContent).toContain('Holiday');
    expect(element.textContent).toContain('Shop announcements');
    expect(element.querySelector('a[href="/price-lists"]')).not.toBeNull();
  });

  it('validates and sends an announcement', () => {
    const fixture = TestBed.createComponent(AnnouncementFormComponent);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    (element.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    fixture.detectChanges();
    expect(element.textContent).toContain('Title is required.');

    const set = (selector: string, value: string) => {
      const input = element.querySelector(selector) as HTMLInputElement;
      input.value = value;
      input.dispatchEvent(new Event('input'));
    };
    set('input[formControlName="title"]', 'Stock count');
    set('textarea[formControlName="message"]', 'Shop closes early on Friday.');
    set('input[formControlName="link"]', 'https://evil.example');
    (element.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    fixture.detectChanges();
    expect(element.textContent).toContain('contains invalid characters');

    set('input[formControlName="link"]', '/products');
    (element.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    const post = http.expectOne(`${api}/notifications/announcements`);
    expect(post.request.body).toEqual({ title: 'Stock count', message: 'Shop closes early on Friday.', link: '/products' });
    post.flush({ announcementId: 'a', queuedAt: '2026-12-09T05:00:00Z' }, { status: 202, statusText: 'Accepted' });
    fixture.detectChanges();
    expect(element.textContent).toContain('Announcement queued');
  });

  it('changes the language from Settings and saves it on the profile', async () => {
    const fixture = TestBed.createComponent(SettingsComponent);
    fixture.detectChanges();
    http.expectOne(`${api}/notifications/push-config`).flush({ enabled: false, provider: 'None', firebase: null, vapidKey: null });
    await flush();
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    expect(element.textContent).toContain('Push notifications are not set up for this installation yet.');
    // Offline data needs order, catalogue and customer permissions.
    expect(element.textContent).not.toContain('Offline data');

    const hindi = Array.from(element.querySelectorAll('input[name="language"]')).find((i) => (i as HTMLInputElement).value === 'hi') as HTMLInputElement;
    hindi.click();
    const translations = TestBed.inject(TranslationService);
    for (let i = 0; i < 100 && translations.language() !== 'hi'; i++) await flush();
    const put = http.expectOne(`${api}/auth/me/preferences`);
    expect(put.request.body).toEqual({ language: 'hi' });
    put.flush({ language: 'hi', supportedLanguages: ['en', 'hi', 'mr'] });
    fixture.detectChanges();
    expect(element.querySelector('h1')!.textContent).toBe('सेटिंग्स');
    expect(element.textContent).toContain('भाषा बदल दी गई।');
    await TestBed.inject(TranslationService).use('en');
  });
});
