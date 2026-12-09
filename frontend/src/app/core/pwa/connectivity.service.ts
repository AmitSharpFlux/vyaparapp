import { DestroyRef, inject, Injectable, signal } from '@angular/core';

/**
 * Online/offline state of the browser. `navigator.onLine` only says whether a network exists, so the state is also
 * set offline when a request fails with status 0 (see {@link reportUnreachable}) and back online on the next success.
 */
@Injectable({ providedIn: 'root' })
export class ConnectivityService {
  private readonly state = signal(typeof navigator === 'undefined' ? true : navigator.onLine);
  /** Increments each time the connection comes back, so listeners can react (e.g. sync drafts). */
  private readonly reconnects = signal(0);

  readonly online = this.state.asReadonly();
  readonly reconnected = this.reconnects.asReadonly();

  constructor() {
    if (typeof window === 'undefined') return;
    const goOnline = () => this.set(true);
    const goOffline = () => this.set(false);
    window.addEventListener('online', goOnline);
    window.addEventListener('offline', goOffline);
    inject(DestroyRef).onDestroy(() => {
      window.removeEventListener('online', goOnline);
      window.removeEventListener('offline', goOffline);
    });
  }

  /** A request could not reach the server. */
  reportUnreachable(): void {
    this.set(false);
  }

  /** A request reached the server. */
  reportReachable(): void {
    this.set(true);
  }

  private set(online: boolean): void {
    if (online === this.state()) return;
    this.state.set(online);
    if (online) this.reconnects.update((n) => n + 1);
  }
}
