import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { translate } from '../../core/i18n/translation.service';
import { apiErrorMessage } from '../billing/billing.models';
import { NotificationPreference, NotificationsService } from './notifications.service';

type Channel = 'inAppEnabled' | 'emailEnabled' | 'pushEnabled';

/** Which notifications the shop sends: in the app, by e-mail and as push messages (shop_settings.manage). */
@Component({
  selector: 'app-notification-preferences',
  imports: [RouterLink, TranslatePipe],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">{{ 'nav.business' | t }}</p>
        <h1>{{ 'preferences.title' | t }}</h1>
        <p>{{ 'preferences.subtitle' | t }}</p>
      </div>
      <div class="ui-actions">
        <a class="ui-btn ui-btn-secondary" routerLink="/notifications/announce">{{ 'notifications.announce' | t }}</a>
        <a class="ui-btn ui-btn-secondary" routerLink="/notifications">{{ 'notifications.backToList' | t }}</a>
      </div>
    </header>

    @if (notice(); as message) { <p class="ui-alert ui-alert-success" role="status">{{ message }}</p> }
    @if (error(); as message) { <p class="ui-alert" role="alert">{{ message }}</p> }

    <section class="ui-card">
      @if (loading()) {
        <p class="ui-muted" aria-live="polite">{{ 'common.loading' | t }}</p>
      } @else {
        <div class="ui-table-wrap">
          <table class="ui-table ui-table-stack">
            <thead>
              <tr>
                <th scope="col">{{ 'preferences.category' | t }}</th>
                <th scope="col">{{ 'preferences.inApp' | t }}</th>
                <th scope="col">{{ 'preferences.email' | t }}</th>
                <th scope="col">{{ 'preferences.push' | t }}</th>
              </tr>
            </thead>
            <tbody>
              @for (item of items(); track item.category) {
                <tr>
                  <td>
                    <strong>{{ categoryLabel(item) }}</strong><br /><small class="ui-muted">{{ item.description }}</small>
                  </td>
                  <td [attr.data-label]="'preferences.inApp' | t">
                    <input type="checkbox" [attr.aria-label]="categoryLabel(item) + ': ' + ('preferences.inApp' | t)" [checked]="item.inAppEnabled"
                      (change)="toggle(item, 'inAppEnabled', $any($event.target).checked)" />
                  </td>
                  <td [attr.data-label]="'preferences.email' | t">
                    <input type="checkbox" [attr.aria-label]="categoryLabel(item) + ': ' + ('preferences.email' | t)" [checked]="item.emailEnabled"
                      (change)="toggle(item, 'emailEnabled', $any($event.target).checked)" />
                  </td>
                  <td [attr.data-label]="'preferences.push' | t">
                    <input type="checkbox" [attr.aria-label]="categoryLabel(item) + ': ' + ('preferences.push' | t)" [checked]="item.pushEnabled"
                      [disabled]="!item.inAppEnabled" (change)="toggle(item, 'pushEnabled', $any($event.target).checked)" />
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        <div class="ui-actions">
          <button class="ui-btn" type="button" [disabled]="busy()" (click)="save()">{{ busy() ? ('common.loading' | t) : ('common.save' | t) }}</button>
        </div>
      }
    </section>
  `,
})
export class NotificationPreferencesComponent {
  private readonly service = inject(NotificationsService);
  protected readonly items = signal<NotificationPreference[]>([]);
  protected readonly loading = signal(true);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly notice = signal<string | null>(null);

  constructor() {
    this.service.preferences().subscribe({
      next: (items) => {
        this.items.set(items.map((x) => ({ ...x, pushEnabled: x.pushEnabled ?? true })));
        this.loading.set(false);
      },
      error: (error: unknown) => {
        this.loading.set(false);
        this.error.set(apiErrorMessage(error, translate('preferences.saveFailed')));
      },
    });
  }

  /** The translated category name; the server's English label when no translation exists. */
  protected categoryLabel(item: NotificationPreference): string {
    const key = `notifications.categories.${item.category}`;
    const text = translate(key);
    return text === key ? item.label : text;
  }

  protected toggle(item: NotificationPreference, field: Channel, value: boolean): void {
    this.items.update((list) => list.map((x) => (x.category === item.category ? { ...x, [field]: value } : x)));
  }

  protected save(): void {
    this.busy.set(true);
    this.error.set(null);
    this.notice.set(null);
    this.service
      .updatePreferences(this.items().map(({ category, inAppEnabled, emailEnabled, pushEnabled }) => ({ category, inAppEnabled, emailEnabled, pushEnabled })))
      .subscribe({
        next: (items) => {
          this.items.set(items);
          this.busy.set(false);
          this.notice.set(translate('preferences.saved'));
        },
        error: (error: unknown) => {
          this.busy.set(false);
          this.error.set(apiErrorMessage(error, translate('preferences.saveFailed')));
        },
      });
  }
}
