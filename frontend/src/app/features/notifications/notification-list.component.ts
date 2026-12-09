import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { AuthenticationService } from '../../core/auth/authentication.service';
import { apiErrorMessage } from '../billing/billing.models';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { translate } from '../../core/i18n/translation.service';
import { EmptyStateComponent, ErrorStateComponent, LoadingStateComponent } from '../../shared/ui/state.components';
import { AppNotification, NotificationPermissions, NotificationsService } from './notifications.service';

/** The signed-in person's notifications for the current shop. */
@Component({
  selector: 'app-notification-list',
  imports: [DatePipe, RouterLink, TranslatePipe, EmptyStateComponent, ErrorStateComponent, LoadingStateComponent],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">{{ 'nav.workspace' | t }}</p>
        <h1>{{ 'notifications.title' | t }}</h1>
        <p>{{ 'notifications.subtitle' | t }}</p>
      </div>
      <div class="ui-actions">
        @if (canManagePreferences()) {
          <a class="ui-btn ui-btn-secondary" routerLink="/notifications/announce">{{ 'notifications.announce' | t }}</a>
          <a class="ui-btn ui-btn-secondary" routerLink="/notifications/preferences">{{ 'nav.notificationSettings' | t }}</a>
        }
        <button class="ui-btn" type="button" [disabled]="busy() || !hasUnread()" (click)="markAll()">{{ 'notifications.markAllRead' | t }}</button>
      </div>
    </header>

    @if (error(); as message) { <app-error-state [message]="message" (retry)="reload()" /> }

    <section class="ui-card">
      <div class="filter" role="group" [attr.aria-label]="'notifications.showLabel' | t">
        <label><input type="radio" name="show" [checked]="!unreadOnly()" (change)="show(false)" /> {{ 'common.all' | t }}</label>
        <label><input type="radio" name="show" [checked]="unreadOnly()" (change)="show(true)" /> {{ 'common.unread' | t }}</label>
      </div>
      @if (loading() && !items().length) {
        <app-loading-state [message]="'notifications.loading' | t" [skeletonRows]="3" />
      } @else if (!items().length) {
        <app-empty-state icon="🔔" [title]="(unreadOnly() ? 'notifications.emptyUnread' : 'notifications.emptyAll') | t" />
      } @else {
        <ul class="list">
          @for (item of items(); track item.notificationId) {
            <li [class.unread]="!item.readAt">
              <button type="button" class="item" (click)="open(item)">
                <strong>{{ item.title }}</strong>
                <span>{{ item.body }}</span>
                <small class="ui-muted">{{ item.createdAt | date: 'medium' }}@if (!item.readAt) { · <span class="ui-badge">{{ 'common.new' | t }}</span> }</small>
              </button>
            </li>
          }
        </ul>
        @if (total() > items().length) {
          <button class="ui-btn ui-btn-secondary" type="button" [disabled]="loading()" (click)="more()">{{ 'common.showMore' | t }}</button>
        }
      }
    </section>
  `,
  styles: [`
    .filter { display: flex; gap: 16px; margin-bottom: 12px; }
    .list { list-style: none; margin: 0 0 12px; padding: 0; }
    .list li { border-bottom: 1px solid #e3e8e5; }
    .list li.unread { background: #f3f8f5; }
    .item { display: grid; gap: 4px; width: 100%; padding: 12px; border: 0; background: none; text-align: left; font: inherit; cursor: pointer; }
    .item:hover, .item:focus-visible { background: rgba(0, 0, 0, 0.04); }
  `],
})
export class NotificationListComponent {
  private readonly service = inject(NotificationsService);
  private readonly router = inject(Router);
  private readonly auth = inject(AuthenticationService);
  // Computed: permissions may still be loading when the page opens.
  protected readonly canManagePreferences = computed(() => this.auth.hasPermission(NotificationPermissions.preferences));

  protected readonly items = signal<AppNotification[]>([]);
  protected readonly total = signal(0);
  protected readonly unreadOnly = signal(false);
  protected readonly loading = signal(true);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  private page = 1;

  constructor() {
    this.load();
  }

  protected hasUnread(): boolean {
    return this.service.unread() > 0 || this.items().some((x) => !x.readAt);
  }

  protected show(unreadOnly: boolean): void {
    this.unreadOnly.set(unreadOnly);
    this.load();
  }

  protected reload(): void {
    this.load();
  }

  protected more(): void {
    this.load(this.page + 1);
  }

  protected open(item: AppNotification): void {
    // Notifications without a page of their own (e.g. announcements) open their details.
    const go = () => void this.router.navigateByUrl(item.link ?? `/notifications/${item.notificationId}`);
    if (item.readAt) { go(); return; }
    this.service.markRead(item.notificationId).subscribe({
      next: (read) => {
        this.items.update((list) => list.map((x) => (x.notificationId === read.notificationId ? read : x)));
        go();
      },
      error: (error: unknown) => this.error.set(apiErrorMessage(error, translate('notifications.updateFailed'))),
    });
  }

  protected markAll(): void {
    this.busy.set(true);
    this.service.markAllRead().subscribe({
      next: () => {
        this.busy.set(false);
        const now = new Date().toISOString();
        this.items.update((list) => (this.unreadOnly() ? [] : list.map((x) => ({ ...x, readAt: x.readAt ?? now }))));
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.error.set(apiErrorMessage(error, translate('notifications.updateFailed')));
      },
    });
  }

  private load(page = 1): void {
    this.loading.set(true);
    this.error.set(null);
    this.service.list(this.unreadOnly(), page).subscribe({
      next: (result) => {
        this.page = page;
        this.items.update((list) => (page === 1 ? result.items : [...list, ...result.items]));
        this.total.set(result.totalCount);
        this.loading.set(false);
      },
      error: (error: unknown) => {
        this.loading.set(false);
        this.error.set(apiErrorMessage(error, translate('notifications.loadFailed')));
      },
    });
  }
}
