import { DestroyRef, inject, Injectable, signal } from '@angular/core';

/** The browser's deferred install prompt (Chromium browsers; not part of the standard DOM types). */
export interface BeforeInstallPromptEvent extends Event {
  prompt(): Promise<void>;
  readonly userChoice: Promise<{ outcome: 'accepted' | 'dismissed' }>;
}

const DISMISSED_KEY = 'vyapar_install_dismissed';

/**
 * "Install Vyapar": on Chromium browsers (Android, Windows, macOS, ChromeOS) the browser's install prompt is offered
 * from our own button; on iPhone and iPad, where there is no prompt, a short "Add to Home Screen" hint is shown
 * instead. Nothing is offered once the app runs installed.
 */
@Injectable({ providedIn: 'root' })
export class InstallService {
  private deferred: BeforeInstallPromptEvent | null = null;

  readonly canInstall = signal(false);
  readonly installed = signal(InstallService.runningStandalone());
  readonly showIosHint = signal(false);
  readonly dismissed = signal(InstallService.readDismissed());

  constructor() {
    if (typeof window === 'undefined') return;
    const onPrompt = (event: Event) => {
      event.preventDefault(); // Show our own button instead of the browser's mini bar.
      this.deferred = event as BeforeInstallPromptEvent;
      this.canInstall.set(true);
    };
    const onInstalled = () => {
      this.deferred = null;
      this.canInstall.set(false);
      this.installed.set(true);
    };
    window.addEventListener('beforeinstallprompt', onPrompt);
    window.addEventListener('appinstalled', onInstalled);
    inject(DestroyRef).onDestroy(() => {
      window.removeEventListener('beforeinstallprompt', onPrompt);
      window.removeEventListener('appinstalled', onInstalled);
    });
    this.showIosHint.set(InstallService.isIos() && !this.installed());
  }

  async install(): Promise<boolean> {
    const prompt = this.deferred;
    if (!prompt) return false;
    await prompt.prompt();
    const choice = await prompt.userChoice;
    this.deferred = null;
    this.canInstall.set(false);
    return choice.outcome === 'accepted';
  }

  /** Hides the install banner on this device (Settings still offers it). */
  dismiss(): void {
    this.dismissed.set(true);
    try {
      localStorage.setItem(DISMISSED_KEY, '1');
    } catch {
      // ignore
    }
  }

  static runningStandalone(): boolean {
    if (typeof window === 'undefined') return false;
    const standalone = typeof window.matchMedia === 'function' && window.matchMedia('(display-mode: standalone)').matches;
    return standalone || (navigator as Navigator & { standalone?: boolean }).standalone === true;
  }

  static isIos(): boolean {
    if (typeof navigator === 'undefined') return false;
    return /iphone|ipad|ipod/i.test(navigator.userAgent) || (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1);
  }

  private static readDismissed(): boolean {
    try {
      return localStorage.getItem(DISMISSED_KEY) === '1';
    } catch {
      return false;
    }
  }
}
