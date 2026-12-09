import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { environment } from '../../../environments/environment';
import { AuthenticationService } from '../../core/auth/authentication.service';
import { BackgroundMonitorComponent } from './background-monitor.component';
import { NotificationBellComponent } from './notification-bell.component';
import { NotificationListComponent } from './notification-list.component';
import { NotificationPreferencesComponent } from './notification-preferences.component';
import { AppNotification, BackgroundEvent, NotificationPreference } from './notifications.service';

const api = environment.apiBaseUrl;
const note = (over: Partial<AppNotification>): AppNotification => ({
  notificationId: 'n', category: 'order_status', title: 'ORD-1 needs confirmation', body: 'Order ORD-1 for Asha moved to Pending confirmation.',
  link: '/orders/o1', createdAt: '2026-12-09T05:00:00Z', readAt: null, ...over,
});
const event = (over: Partial<BackgroundEvent>): BackgroundEvent => ({
  outboxMessageId: 'e', eventType: 'orders.status_changed', status: 'processed', attempts: 1, lastError: null, occurredAt: '2026-12-09T05:00:00Z',
  lastAttemptAt: null, nextAttemptAt: null, processedAt: null, deadLetteredAt: null, durationMs: 12, ...over,
});

describe('Notifications', () => {
  let http: HttpTestingController;
  let permissions: Set<string>;

  beforeEach(() => {
    permissions = new Set(['shop_settings.manage', 'background_jobs.view', 'background_jobs.manage']);
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(), provideHttpClientTesting(), provideRouter([]),
        { provide: AuthenticationService, useValue: { hasPermission: (code: string) => permissions.has(code) } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('shows the unread count on the bell', () => {
    const fixture = TestBed.createComponent(NotificationBellComponent);
    fixture.detectChanges();
    http.expectOne(`${api}/notifications/unread-count`).flush({ unreadCount: 3 });
    fixture.detectChanges();
    const link = (fixture.nativeElement as HTMLElement).querySelector('a')!;
    expect(link.getAttribute('aria-label')).toBe('3 unread notifications');
    expect(link.textContent).toContain('3');
    fixture.destroy();
  });

  it('lists notifications, opens one (marking it read) and marks all read', async () => {
    const router = TestBed.inject(Router);
    const navigate = vi.spyOn(router, 'navigateByUrl').mockResolvedValue(true);
    const fixture = TestBed.createComponent(NotificationListComponent);
    fixture.detectChanges();
    http.expectOne((r) => r.url === `${api}/notifications` && r.params.get('unreadOnly') === 'false').flush({
      items: [note({ notificationId: 'a' }), note({ notificationId: 'b', title: 'Low stock: RICE-1KG', link: '/inventory/low-stock', readAt: '2026-12-09T06:00:00Z' })],
      page: 1, pageSize: 20, totalCount: 2,
    });
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    expect(element.querySelectorAll('li').length).toBe(2);
    expect(element.querySelectorAll('li.unread').length).toBe(1);
    expect(element.textContent).toContain('Notification settings');

    (element.querySelector('li.unread button') as HTMLButtonElement).click();
    http.expectOne(`${api}/notifications/a/read`).flush(note({ notificationId: 'a', readAt: '2026-12-09T07:00:00Z' }));
    fixture.detectChanges();
    expect(navigate).toHaveBeenCalledWith('/orders/o1');
    expect(element.querySelectorAll('li.unread').length).toBe(0);

    const markAll = Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.includes('Mark all as read')) as HTMLButtonElement;
    expect(markAll.disabled).toBe(true);
  });

  it('saves notification preferences', () => {
    const prefs: NotificationPreference[] = [
      { category: 'order_status', label: 'Order status', description: 'd', inAppEnabled: true, emailEnabled: false, pushEnabled: true, isDefault: true },
      { category: 'payment_reminder', label: 'Payment reminders', description: 'd', inAppEnabled: true, emailEnabled: false, pushEnabled: true, isDefault: true },
    ];
    const fixture = TestBed.createComponent(NotificationPreferencesComponent);
    fixture.detectChanges();
    http.expectOne(`${api}/notifications/preferences`).flush(prefs);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const email = element.querySelector('input[aria-label="Payment reminders: E-mail"]') as HTMLInputElement;
    email.checked = true;
    email.dispatchEvent(new Event('change'));
    (Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.includes('Save')) as HTMLButtonElement).click();
    const put = http.expectOne(`${api}/notifications/preferences`);
    expect(put.request.method).toBe('PUT');
    expect(put.request.body.items[1]).toEqual({ category: 'payment_reminder', inAppEnabled: true, emailEnabled: true, pushEnabled: true });
    put.flush(prefs.map((p) => (p.category === 'payment_reminder' ? { ...p, emailEnabled: true, isDefault: false } : p)));
    fixture.detectChanges();
    expect(element.textContent).toContain('Notification settings saved.');
  });

  it('shows background health and retries a failed event', () => {
    const fixture = TestBed.createComponent(BackgroundMonitorComponent);
    fixture.detectChanges();
    http.expectOne(`${api}/background/summary`).flush({
      workerOnline: false, byStatus: [{ status: 'dead_letter', count: 1 }, { status: 'pending', count: 2 }], processedLast24Hours: 5,
      averageDurationMs: 40, pendingEmails: 0, failedEmails: 0, recentFailures: [],
    });
    http.expectOne((r) => r.url === `${api}/background/events`).flush({
      items: [event({ outboxMessageId: 'dead', status: 'dead_letter', attempts: 8, lastError: 'TimeoutException: SMTP' }), event({})],
      page: 1, pageSize: 25, totalCount: 2,
    });
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    expect(element.textContent).toContain('Offline');
    expect(element.textContent).toContain('Order status change');
    expect(element.textContent).toContain('TimeoutException: SMTP');
    const retry = Array.from(element.querySelectorAll('button')).filter((b) => b.textContent?.trim() === 'Retry');
    expect(retry.length).toBe(1);
    retry[0].click();
    http.expectOne(`${api}/background/events/dead/retry`).flush(event({ outboxMessageId: 'dead', status: 'pending', attempts: 0 }));
    fixture.detectChanges();
    expect(element.textContent).toContain('Order status change was queued again.');
  });

  it('hides retry without background_jobs.manage', () => {
    permissions.delete('background_jobs.manage');
    const fixture = TestBed.createComponent(BackgroundMonitorComponent);
    fixture.detectChanges();
    http.expectOne(`${api}/background/summary`).flush({ workerOnline: true, byStatus: [], processedLast24Hours: 0, averageDurationMs: null, pendingEmails: 0, failedEmails: 0, recentFailures: [] });
    http.expectOne((r) => r.url === `${api}/background/events`).flush({ items: [event({ status: 'dead_letter' })], page: 1, pageSize: 25, totalCount: 1 });
    fixture.detectChanges();
    expect(Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('button')).some((b) => b.textContent?.trim() === 'Retry')).toBe(false);
  });
});
