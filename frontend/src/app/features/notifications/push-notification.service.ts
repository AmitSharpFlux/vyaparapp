import { HttpClient } from '@angular/common/http';
import { DestroyRef, inject, Injectable, InjectionToken, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { SwPush } from '@angular/service-worker';
import { firstValueFrom, Observable, of } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AuthenticationService } from '../../core/auth/authentication.service';

export interface FirebaseWebConfig {
  apiKey: string;
  authDomain: string | null;
  projectId: string;
  messagingSenderId: string;
  appId: string;
}

export interface PushConfig {
  enabled: boolean;
  provider: string;
  firebase: FirebaseWebConfig | null;
  vapidKey: string | null;
}

/** Gets and deletes this browser's Firebase registration token. Swapped out in tests. */
export interface PushTokenProvider {
  getToken(config: FirebaseWebConfig, vapidKey: string, registration: ServiceWorkerRegistration): Promise<string>;
  deleteToken(config: FirebaseWebConfig): Promise<void>;
}

function firebaseOptions(config: FirebaseWebConfig) {
  return { ...config, authDomain: config.authDomain ?? undefined };
}

/** Firebase is only downloaded when someone turns push on. */
export const PUSH_TOKEN_PROVIDER = new InjectionToken<PushTokenProvider>('PUSH_TOKEN_PROVIDER', {
  providedIn: 'root',
  factory: () => ({
    async getToken(config, vapidKey, registration) {
      const { initializeApp, getApps } = await import('firebase/app');
      const { getMessaging, getToken } = await import('firebase/messaging');
      const app = getApps()[0] ?? initializeApp(firebaseOptions(config));
      return getToken(getMessaging(app), { vapidKey, serviceWorkerRegistration: registration });
    },
    async deleteToken(config) {
      const { initializeApp, getApps } = await import('firebase/app');
      const { getMessaging, deleteToken } = await import('firebase/messaging');
      await deleteToken(getMessaging(getApps()[0] ?? initializeApp(firebaseOptions(config))));
    },
  }),
});

export type PushState = 'unknown' | 'unsupported' | 'unconfigured' | 'denied' | 'off' | 'on';

export interface IncomingPush {
  title: string;
  body: string;
  link: string | null;
}

/**
 * Browser push for this device. Registration needs a signed-in session and is tied to the user and business on the
 * server; the token is removed from the server before signing out, so a shared device stops receiving the previous
 * person's notifications. Messages are shown by the Angular service worker (no separate Firebase worker); while the
 * app is open, a push also refreshes the bell and shows a short in-app message.
 */
@Injectable({ providedIn: 'root' })
export class PushNotificationService {
  private readonly http = inject(HttpClient);
  private readonly swPush = inject(SwPush);
  private readonly auth = inject(AuthenticationService);
  private readonly tokens = inject(PUSH_TOKEN_PROVIDER);
  private readonly destroyRef = inject(DestroyRef);
  private readonly base = `${environment.apiBaseUrl}/notifications`;
  private config: PushConfig | null = null;
  private listening = false;

  readonly state = signal<PushState>('unknown');
  readonly busy = signal(false);
  readonly incoming = signal<IncomingPush | null>(null);

  constructor() {
    this.auth.registerBeforeLogout(() => this.unregister());
  }

  supported(): boolean {
    return this.swPush.isEnabled && typeof window !== 'undefined' && 'Notification' in window && 'PushManager' in window;
  }

  /** Reads the server's push configuration and this device's state; re-registers an existing token (keeps it current). */
  async init(): Promise<PushState> {
    this.listen();
    if (!this.supported()) return this.set('unsupported');
    try {
      this.config = await firstValueFrom(this.http.get<PushConfig>(`${this.base}/push-config`));
    } catch {
      return this.set('unknown');
    }
    if (!isUsable(this.config)) return this.set('unconfigured');
    if (Notification.permission === 'denied') return this.set('denied');
    const token = this.storedToken();
    if (token && Notification.permission === 'granted') {
      try {
        await firstValueFrom(this.http.post(`${this.base}/push-subscriptions`, { token }));
        return this.set('on');
      } catch {
        return this.set('on');
      }
    }
    return this.set('off');
  }

  async enable(): Promise<PushState> {
    if (!this.supported()) return this.set('unsupported');
    if (!this.config) await this.init();
    if (!isUsable(this.config)) return this.set('unconfigured');
    this.busy.set(true);
    try {
      const permission = await Notification.requestPermission();
      if (permission !== 'granted') return this.set(permission === 'denied' ? 'denied' : 'off');
      const registration = await navigator.serviceWorker.getRegistration();
      if (!registration) throw new Error('The service worker is not registered.');
      const token = await this.tokens.getToken(this.config!.firebase!, this.config!.vapidKey!, registration);
      await firstValueFrom(this.http.post(`${this.base}/push-subscriptions`, { token }));
      this.storeToken(token);
      return this.set('on');
    } finally {
      this.busy.set(false);
    }
  }

  async disable(): Promise<PushState> {
    this.busy.set(true);
    try {
      await firstValueFrom(this.unregister());
      return this.set(this.supported() && isUsable(this.config) ? 'off' : this.state());
    } finally {
      this.busy.set(false);
    }
  }

  /** Removes this device's registration on the server and in Firebase. Never fails (used before sign-out). */
  unregister(): Observable<unknown> {
    const token = this.storedToken();
    if (!token) return of(null);
    return new Observable((subscriber) => {
      const run = async () => {
        try {
          await firstValueFrom(this.http.delete(`${this.base}/push-subscriptions`, { body: { token } }));
        } catch {
          // The server forgets unused tokens anyway; signing out must not fail because of this.
        }
        try {
          if (this.config?.firebase) await this.tokens.deleteToken(this.config.firebase);
        } catch {
          // ignore
        }
        this.clearToken();
        if (this.state() === 'on') this.state.set('off');
        subscriber.next(null);
        subscriber.complete();
      };
      void run();
    });
  }

  /** While the app is open: a push refreshes the in-app list and shows a short message. */
  private listen(): void {
    if (this.listening || !this.swPush.isEnabled) return;
    this.listening = true;
    this.swPush.messages.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((message) => {
      const payload = message as { notification?: { title?: string; body?: string; data?: { onActionClick?: { default?: { url?: string } } } } };
      const n = payload?.notification;
      if (n?.title) this.incoming.set({ title: String(n.title), body: String(n.body ?? ''), link: sanitizeLink(n.data?.onActionClick?.default?.url) });
    });
  }

  private set(state: PushState): PushState {
    this.state.set(state);
    return state;
  }

  private key(): string {
    return `vyapar_push_token:${this.auth.activeUserId() ?? 'anonymous'}`;
  }

  private storedToken(): string | null {
    try {
      return localStorage.getItem(this.key());
    } catch {
      return null;
    }
  }

  private storeToken(token: string): void {
    try {
      localStorage.setItem(this.key(), token);
    } catch {
      // ignore
    }
  }

  private clearToken(): void {
    try {
      localStorage.removeItem(this.key());
    } catch {
      // ignore
    }
  }
}

function isUsable(config: PushConfig | null): boolean {
  return !!config?.enabled && !!config.firebase && !!config.vapidKey;
}

/** Only links inside this app are followed. */
export function sanitizeLink(link: unknown): string | null {
  return typeof link === 'string' && link.startsWith('/') && !link.startsWith('//') ? link : null;
}
