import { HttpClient } from '@angular/common/http';
import { inject, Injectable, signal } from '@angular/core';
import { map, Observable, tap } from 'rxjs';
import { environment } from '../../../environments/environment';

export const NotificationPermissions = {
  preferences: 'shop_settings.manage',
  backgroundView: 'background_jobs.view',
  backgroundManage: 'background_jobs.manage',
} as const;

export interface AppNotification {
  notificationId: string;
  category: string;
  title: string;
  body: string;
  link: string | null;
  createdAt: string;
  readAt: string | null;
}

export interface Paged<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export interface NotificationPreference {
  category: string;
  label: string;
  description: string;
  inAppEnabled: boolean;
  emailEnabled: boolean;
  pushEnabled: boolean;
  isDefault: boolean;
}

export interface AnnouncementInput {
  title: string;
  message: string;
  link: string | null;
}

/**
 * Keeps only well-formed notifications and only in-app links (a notification's link is followed on click, so a
 * malformed or external link from a compromised response must never navigate away).
 */
export function sanitizeNotification(value: unknown): AppNotification | null {
  if (!value || typeof value !== 'object') return null;
  const n = value as Record<string, unknown>;
  if (typeof n['notificationId'] !== 'string' || typeof n['title'] !== 'string' || typeof n['createdAt'] !== 'string') return null;
  const link = typeof n['link'] === 'string' && n['link'].startsWith('/') && !n['link'].startsWith('//') ? n['link'] : null;
  return {
    notificationId: n['notificationId'],
    category: typeof n['category'] === 'string' ? n['category'] : 'announcement',
    title: n['title'],
    body: typeof n['body'] === 'string' ? n['body'] : '',
    link,
    createdAt: n['createdAt'],
    readAt: typeof n['readAt'] === 'string' ? n['readAt'] : null,
  };
}

export interface BackgroundEvent {
  outboxMessageId: string;
  eventType: string;
  status: 'pending' | 'processing' | 'processed' | 'failed' | 'dead_letter' | string;
  attempts: number;
  lastError: string | null;
  occurredAt: string;
  lastAttemptAt: string | null;
  nextAttemptAt: string | null;
  processedAt: string | null;
  deadLetteredAt: string | null;
  durationMs: number | null;
}

export interface BackgroundSummary {
  workerOnline: boolean;
  byStatus: { status: string; count: number }[];
  processedLast24Hours: number;
  averageDurationMs: number | null;
  pendingEmails: number;
  failedEmails: number;
  recentFailures: BackgroundEvent[];
}

/** Friendly names of the background event types. */
export const eventTypeLabels: Record<string, string> = {
  'orders.status_changed': 'Order status change',
  'orders.fulfillment_updated': 'Bulk fulfillment update',
  'returns.status_changed': 'Return approval step',
  'inventory.low_stock': 'Low-stock alert',
  'reports.export_requested': 'Report export',
  'payments.recorded': 'Payment received',
  'notifications.announcement': 'Shop announcement',
};

export const statusLabels: Record<string, string> = {
  pending: 'Waiting',
  processing: 'Running',
  processed: 'Done',
  failed: 'Retrying',
  dead_letter: 'Failed',
};

@Injectable({ providedIn: 'root' })
export class NotificationsService {
  private readonly http = inject(HttpClient);
  private readonly url = `${environment.apiBaseUrl}/notifications`;
  private readonly backgroundUrl = `${environment.apiBaseUrl}/background`;

  /** Unread count shown on the bell; refreshed by polling and after reading. */
  readonly unread = signal(0);

  list(unreadOnly = false, page = 1, pageSize = 20): Observable<Paged<AppNotification>> {
    return this.http.get<Paged<AppNotification>>(this.url, { params: { unreadOnly, page, pageSize } }).pipe(
      map((result) => ({
        ...result,
        items: (Array.isArray(result?.items) ? result.items : []).map(sanitizeNotification).filter((x): x is AppNotification => x !== null),
        totalCount: Number(result?.totalCount) || 0,
      })),
    );
  }

  get(id: string): Observable<AppNotification> {
    return this.http.get<AppNotification>(`${this.url}/${encodeURIComponent(id)}`).pipe(
      map((value) => {
        const item = sanitizeNotification(value);
        if (!item) throw new Error('Invalid notification.');
        return item;
      }),
    );
  }

  refreshUnread(): Observable<{ unreadCount: number }> {
    return this.http.get<{ unreadCount: number }>(`${this.url}/unread-count`).pipe(
      tap((x) => this.unread.set(Math.max(0, Math.floor(Number(x?.unreadCount) || 0)))),
    );
  }

  markRead(id: string): Observable<AppNotification> {
    return this.http.post<AppNotification>(`${this.url}/${encodeURIComponent(id)}/read`, {}).pipe(
      map((value) => sanitizeNotification(value) ?? (value as AppNotification)),
      tap(() => this.unread.update((n) => Math.max(0, n - 1))),
    );
  }

  announce(input: AnnouncementInput): Observable<{ announcementId: string; queuedAt: string }> {
    return this.http.post<{ announcementId: string; queuedAt: string }>(`${this.url}/announcements`, input);
  }

  markAllRead(): Observable<{ updated: number }> {
    return this.http.post<{ updated: number }>(`${this.url}/read-all`, {}).pipe(tap(() => this.unread.set(0)));
  }

  preferences(): Observable<NotificationPreference[]> {
    return this.http.get<NotificationPreference[]>(`${this.url}/preferences`);
  }

  updatePreferences(items: Pick<NotificationPreference, 'category' | 'inAppEnabled' | 'emailEnabled' | 'pushEnabled'>[]): Observable<NotificationPreference[]> {
    return this.http.put<NotificationPreference[]>(`${this.url}/preferences`, { items });
  }

  backgroundSummary(): Observable<BackgroundSummary> {
    return this.http.get<BackgroundSummary>(`${this.backgroundUrl}/summary`);
  }

  backgroundEvents(status: string, page = 1, pageSize = 25): Observable<Paged<BackgroundEvent>> {
    const params: Record<string, string | number> = { page, pageSize };
    if (status) params['status'] = status;
    return this.http.get<Paged<BackgroundEvent>>(`${this.backgroundUrl}/events`, { params });
  }

  retry(id: string): Observable<BackgroundEvent> {
    return this.http.post<BackgroundEvent>(`${this.backgroundUrl}/events/${id}/retry`, {});
  }
}
