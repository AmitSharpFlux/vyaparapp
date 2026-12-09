import { Component, effect, inject, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslatePipe } from '../../../core/i18n/translate.pipe';
import { translate } from '../../../core/i18n/translation.service';
import { ConnectivityService } from '../../../core/pwa/connectivity.service';
import { InstallService } from '../../../core/pwa/install.service';
import { PwaUpdateService } from '../../../core/pwa/pwa-update.service';
import { ToastService } from '../../../core/pwa/toast.service';

/**
 * App-wide status: offline banner, "new version" banner, install offer and toasts. Lives in the root component, so it
 * also shows on sign-in pages.
 */
@Component({
  selector: 'app-pwa-status',
  imports: [RouterLink, TranslatePipe],
  template: `
    @if (!connectivity.online()) {
      <div class="banner offline" role="status" aria-live="polite">
        <span aria-hidden="true">⚡</span> {{ 'pwa.offlineBanner' | t }}
      </div>
    }
    @if (updates.updateReady()) {
      <div class="banner update" role="status" aria-live="polite">
        <span>{{ 'pwa.updateAvailable' | t }}</span>
        <span class="buttons">
          <button type="button" class="primary" (click)="updates.activate()">{{ 'pwa.updateNow' | t }}</button>
          <button type="button" (click)="updates.dismiss()">{{ 'pwa.later' | t }}</button>
        </span>
      </div>
    }
    @if (updates.broken()) {
      <div class="banner offline" role="alert">
        <span>{{ 'pwa.updateFailed' | t }}</span>
        <span class="buttons"><button type="button" class="primary" (click)="updates.reload()">{{ 'common.reload' | t }}</button></span>
      </div>
    }
    @if (install.canInstall() && !install.dismissed() && !install.installed()) {
      <div class="banner install" role="region" [attr.aria-label]="'pwa.installTitle' | t">
        <img src="icons/icon-72x72.png" alt="" width="36" height="36" />
        <span><strong>{{ 'pwa.installTitle' | t }}</strong><br /><small>{{ 'pwa.installBody' | t }}</small></span>
        <span class="buttons">
          <button type="button" class="primary" (click)="install.install()">{{ 'pwa.install' | t }}</button>
          <button type="button" (click)="install.dismiss()">{{ 'pwa.later' | t }}</button>
        </span>
      </div>
    }

    <div class="toasts" aria-live="polite">
      @for (toast of toasts.toasts(); track toast.id) {
        <div class="toast" [class]="'toast ' + toast.tone">
          <span>
            @if (toast.link) { <a [routerLink]="toast.link" (click)="toasts.dismiss(toast.id)"><strong>{{ toast.text }}</strong></a> }
            @else { <strong>{{ toast.text }}</strong> }
            @if (toast.detail) { <br /><small>{{ toast.detail }}</small> }
          </span>
          <button type="button" [attr.aria-label]="'common.dismiss' | t" (click)="toasts.dismiss(toast.id)">×</button>
        </div>
      }
    </div>
  `,
  styles: [`
    :host { position: sticky; top: 0; z-index: 60; display: block; }
    .banner { display: flex; flex-wrap: wrap; align-items: center; gap: 10px 14px; padding: 10px 18px; font-size: 0.86rem;
              padding-top: max(10px, env(safe-area-inset-top)); }
    .banner.offline { color: #5a3d00; background: #fff3cd; border-bottom: 1px solid #f0dc9c; }
    .banner.update { color: #fff; background: #123c2c; }
    .banner.install { color: #1d3025; background: #fff; border-bottom: 1px solid #e3e9e2; box-shadow: 0 6px 18px rgb(15 50 37 / 8%); }
    .banner.install img { border-radius: 9px; }
    .banner.install small { color: #607066; }
    .buttons { display: flex; gap: 8px; margin-left: auto; }
    .banner button { min-height: 36px; padding: 6px 14px; border: 1px solid currentColor; border-radius: 9px; color: inherit; background: transparent; cursor: pointer; }
    .banner button.primary { border-color: #f2c75c; color: #123c2c; background: #f2c75c; font-weight: 700; }
    .toasts { position: fixed; right: 16px; bottom: calc(16px + env(safe-area-inset-bottom)); z-index: 80; display: grid; gap: 8px; width: min(380px, calc(100vw - 32px)); }
    .toast { display: flex; align-items: flex-start; justify-content: space-between; gap: 10px; padding: 12px 14px; border-radius: 12px;
             color: #fff; background: #1d3025; box-shadow: 0 12px 30px rgb(10 30 20 / 25%); font-size: 0.86rem; }
    .toast.success { background: #1f6b45; }
    .toast.warning { background: #8a5a00; }
    .toast a { color: inherit; }
    .toast button { border: 0; color: inherit; background: none; font-size: 1.2rem; line-height: 1; cursor: pointer; }
    @media (max-width: 850px) { .toasts { bottom: calc(84px + env(safe-area-inset-bottom)); left: 16px; right: 16px; width: auto; } }
  `],
})
export class PwaStatusComponent {
  protected readonly connectivity = inject(ConnectivityService);
  protected readonly updates = inject(PwaUpdateService);
  protected readonly install = inject(InstallService);
  protected readonly toasts = inject(ToastService);

  constructor() {
    this.updates.start();
    // "Back online" after an offline period (not on start-up).
    let wasOffline = !this.connectivity.online();
    effect(() => {
      const online = this.connectivity.online();
      untracked(() => {
        if (online && wasOffline) this.toasts.show(translate('pwa.backOnline'), { tone: 'success', durationMs: 3000 });
        wasOffline = !online;
      });
    });
  }
}
