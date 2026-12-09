import { DatePipe } from '@angular/common';
import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { LanguageCode, translate, TranslationService } from '../../core/i18n/translation.service';
import { UserPreferencesService } from '../../core/i18n/user-preferences.service';
import { ConnectivityService } from '../../core/pwa/connectivity.service';
import { InstallService } from '../../core/pwa/install.service';
import { PwaUpdateService } from '../../core/pwa/pwa-update.service';
import { PushNotificationService } from '../notifications/push-notification.service';
import { OfflineCatalogueService } from '../orders/offline/offline-catalogue.service';

/** Personal settings for this person and device: language, push, install, offline data and updates. */
@Component({
  selector: 'app-settings',
  imports: [DatePipe, RouterLink, TranslatePipe],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">{{ 'nav.workspace' | t }}</p>
        <h1>{{ 'settings.title' | t }}</h1>
        <p>{{ 'settings.subtitle' | t }}</p>
      </div>
    </header>

    @if (notice(); as message) { <p class="ui-alert ui-alert-success" role="status">{{ message }}</p> }
    @if (error(); as message) { <p class="ui-alert" role="alert">{{ message }}</p> }

    <div class="grid">
      <section class="ui-card" aria-labelledby="language-heading">
        <h2 id="language-heading">{{ 'settings.language' | t }}</h2>
        <p class="ui-muted">{{ 'settings.languageHelp' | t }}</p>
        <div class="languages" role="radiogroup" [attr.aria-label]="'settings.language' | t">
          @for (option of translations.languages; track option.code) {
            <label class="language" [class.selected]="translations.language() === option.code">
              <input type="radio" name="language" [value]="option.code" [checked]="translations.language() === option.code"
                [disabled]="savingLanguage()" (change)="chooseLanguage(option.code)" />
              <strong [attr.lang]="option.code">{{ option.nativeName }}</strong>
              <small>{{ option.englishName }}</small>
            </label>
          }
        </div>
      </section>

      <section class="ui-card" aria-labelledby="push-heading">
        <h2 id="push-heading">{{ 'settings.pushTitle' | t }}</h2>
        <p class="ui-muted">{{ 'settings.pushHelp' | t }}</p>
        @switch (push.state()) {
          @case ('on') {
            <p>✅ {{ 'settings.pushOn' | t }}</p>
            <button class="ui-btn ui-btn-secondary" type="button" [disabled]="push.busy()" (click)="disablePush()">{{ 'settings.pushDisable' | t }}</button>
          }
          @case ('off') {
            <p>{{ 'settings.pushOff' | t }}</p>
            <button class="ui-btn" type="button" [disabled]="push.busy() || !connectivity.online()" (click)="enablePush()">{{ 'settings.pushEnable' | t }}</button>
          }
          @case ('denied') { <p class="ui-alert">{{ 'settings.pushDenied' | t }}</p> }
          @case ('unsupported') { <p class="ui-muted">{{ 'settings.pushUnsupported' | t }}</p> }
          @case ('unconfigured') { <p class="ui-muted">{{ 'settings.pushNotConfigured' | t }}</p> }
          @default { <p class="ui-muted">{{ 'common.loading' | t }}</p> }
        }
      </section>

      <section class="ui-card" aria-labelledby="install-heading">
        <h2 id="install-heading">{{ 'settings.installTitle' | t }}</h2>
        @if (install.installed()) {
          <p>✅ {{ 'pwa.installed' | t }}</p>
        } @else {
          <p class="ui-muted">{{ 'pwa.installBody' | t }}</p>
          @if (install.canInstall()) {
            <button class="ui-btn" type="button" (click)="install.install()">{{ 'pwa.install' | t }}</button>
          } @else if (install.showIosHint()) {
            <p>{{ 'pwa.iosInstall' | t }}</p>
          }
        }
      </section>

      @if (offline.canUseOffline()) {
        <section class="ui-card" aria-labelledby="offline-heading">
          <h2 id="offline-heading">{{ 'settings.offlineTitle' | t }}</h2>
          <p class="ui-muted">{{ 'settings.offlineHelp' | t }}</p>
          <dl class="ui-dl">
            <div><dt>{{ 'settings.lastSaved' | t }}</dt><dd>{{ offline.info().savedAt ? (offline.info().savedAt | date: 'medium') : ('common.never' | t) }}</dd></div>
            <div><dt>{{ 'nav.products' | t }}</dt><dd>{{ 'settings.products' | t: { count: offline.info().skus } }}</dd></div>
            <div><dt>{{ 'nav.customers' | t }}</dt><dd>{{ 'settings.customers' | t: { count: offline.info().customers } }}</dd></div>
          </dl>
          <div class="ui-actions">
            <button class="ui-btn" type="button" [disabled]="offline.downloading() || !connectivity.online()" (click)="downloadOffline()">
              {{ offline.downloading() ? ('settings.downloading' | t) : ('settings.downloadNow' | t) }}
            </button>
            <button class="ui-btn ui-btn-secondary" type="button" [disabled]="offline.downloading() || !offline.info().savedAt" (click)="clearOffline()">{{ 'settings.clear' | t }}</button>
            <a class="ui-btn ui-btn-secondary" routerLink="/orders/offline-drafts">{{ 'settings.draftsLink' | t }}</a>
          </div>
        </section>
      }

      <section class="ui-card" aria-labelledby="updates-heading">
        <h2 id="updates-heading">{{ 'settings.updatesTitle' | t }}</h2>
        @if (updates.enabled) {
          <button class="ui-btn ui-btn-secondary" type="button" [disabled]="updates.checking() || !connectivity.online()" (click)="checkUpdates()">{{ 'settings.checkUpdates' | t }}</button>
        } @else {
          <p class="ui-muted">{{ 'settings.updatesUnavailable' | t }}</p>
        }
      </section>
    </div>
  `,
  styles: [`
    .grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 340px), 1fr)); gap: 18px; align-items: start; }
    h2 { margin: 0 0 6px; font-size: 1.05rem; }
    .languages { display: grid; gap: 8px; margin-top: 12px; }
    .language { display: grid; grid-template-columns: auto 1fr auto; align-items: center; gap: 10px; min-height: 48px; padding: 10px 12px;
                border: 1px solid #dce5dc; border-radius: 12px; cursor: pointer; }
    .language.selected { border-color: #285b43; background: #edf5ee; }
    .language small { color: #6c7a71; }
    .ui-actions { margin-top: 14px; }
  `],
})
export class SettingsComponent implements OnInit {
  protected readonly translations = inject(TranslationService);
  private readonly preferences = inject(UserPreferencesService);
  protected readonly push = inject(PushNotificationService);
  protected readonly install = inject(InstallService);
  protected readonly updates = inject(PwaUpdateService);
  protected readonly offline = inject(OfflineCatalogueService);
  protected readonly connectivity = inject(ConnectivityService);

  protected readonly savingLanguage = signal(false);
  protected readonly notice = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly languageName = computed(() => this.translations.languages.find((l) => l.code === this.translations.language())?.nativeName);

  ngOnInit(): void {
    void this.push.init();
    void this.offline.refreshInfo();
  }

  protected async chooseLanguage(code: LanguageCode): Promise<void> {
    this.notice.set(null);
    this.error.set(null);
    await this.translations.use(code);
    this.savingLanguage.set(true);
    this.preferences.save(code).subscribe({
      next: () => {
        this.savingLanguage.set(false);
        this.notice.set(translate('settings.languageSaved'));
      },
      error: () => {
        this.savingLanguage.set(false);
        this.error.set(translate('settings.languageFailed'));
      },
    });
  }

  protected async enablePush(): Promise<void> {
    this.error.set(null);
    try {
      await this.push.enable();
    } catch {
      this.error.set(translate('settings.pushFailed'));
    }
  }

  protected async disablePush(): Promise<void> {
    await this.push.disable();
  }

  protected async downloadOffline(): Promise<void> {
    this.notice.set(null);
    this.error.set(null);
    try {
      await this.offline.download();
      this.notice.set(translate('settings.downloaded'));
    } catch {
      this.error.set(translate('settings.downloadFailed'));
    }
  }

  protected async clearOffline(): Promise<void> {
    await this.offline.clear();
    this.notice.set(translate('settings.cleared'));
  }

  protected async checkUpdates(): Promise<void> {
    const found = await this.updates.check();
    if (!found) this.notice.set(translate('settings.upToDate'));
  }
}
