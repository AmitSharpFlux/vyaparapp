import { ApplicationRef, DestroyRef, inject, Injectable, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { SwUpdate, VersionReadyEvent } from '@angular/service-worker';
import { concat, filter, first, interval } from 'rxjs';

const CHECK_EVERY_MS = 6 * 60 * 60 * 1000;

/**
 * New versions: the service worker downloads them in the background; once one is ready, a banner offers to switch.
 * Nothing reloads by itself, so no one loses a form half filled in. If the cached version becomes unusable (for
 * example the browser evicted part of it), the page is reloaded on the user's confirmation.
 */
@Injectable({ providedIn: 'root' })
export class PwaUpdateService {
  private readonly updates = inject(SwUpdate);
  private readonly appRef = inject(ApplicationRef);
  private readonly destroyRef = inject(DestroyRef);

  readonly enabled = this.updates.isEnabled;
  readonly updateReady = signal(false);
  readonly broken = signal(false);
  readonly checking = signal(false);
  private started = false;

  start(): void {
    if (!this.updates.isEnabled || this.started) return;
    this.started = true;
    this.updates.versionUpdates
      .pipe(filter((event): event is VersionReadyEvent => event.type === 'VERSION_READY'), takeUntilDestroyed(this.destroyRef))
      .subscribe(() => this.updateReady.set(true));
    this.updates.unrecoverable.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(() => this.broken.set(true));
    // Check periodically once the app is stable (checking earlier would keep it from becoming stable).
    concat(this.appRef.isStable.pipe(first((stable) => stable)), interval(CHECK_EVERY_MS))
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => void this.check());
  }

  /** Returns true when a new version was found. */
  async check(): Promise<boolean> {
    if (!this.updates.isEnabled) return false;
    this.checking.set(true);
    try {
      return await this.updates.checkForUpdate();
    } catch {
      return false;
    } finally {
      this.checking.set(false);
    }
  }

  async activate(): Promise<void> {
    try {
      if (this.updates.isEnabled) await this.updates.activateUpdate();
    } finally {
      this.reload();
    }
  }

  dismiss(): void {
    this.updateReady.set(false);
  }

  /** Separate so tests can replace it. */
  reload(): void {
    document.location.reload();
  }
}
