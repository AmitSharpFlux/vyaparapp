import { DatePipe } from '@angular/common';
import { Component, inject, input, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslatePipe } from '../../core/i18n/translate.pipe';
import { translate } from '../../core/i18n/translation.service';
import { AppNotification, NotificationsService } from './notifications.service';

/** One notification in full; opening it marks it read. */
@Component({
  selector: 'app-notification-detail',
  imports: [DatePipe, RouterLink, TranslatePipe],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">{{ 'notifications.title' | t }}</p>
        <h1>{{ item()?.title ?? ('notifications.detailTitle' | t) }}</h1>
      </div>
      <a class="ui-btn ui-btn-secondary" routerLink="/notifications">{{ 'notifications.backToList' | t }}</a>
    </header>

    @if (loading()) {
      <p class="ui-muted" aria-live="polite">{{ 'common.loading' | t }}</p>
    } @else if (error(); as message) {
      <p class="ui-alert" role="alert">{{ message }}</p>
    } @else if (item(); as n) {
      <section class="ui-card detail">
        <span class="ui-badge">{{ categoryLabel(n.category) }}</span>
        <p class="body">{{ n.body }}</p>
        <dl>
          <dt>{{ 'notifications.received' | t }}</dt><dd>{{ n.createdAt | date: 'medium' }}</dd>
          @if (n.readAt) { <dt>{{ 'notifications.readAt' | t }}</dt><dd>{{ n.readAt | date: 'medium' }}</dd> }
        </dl>
        @if (n.link) {
          <div class="ui-actions"><a class="ui-btn" [routerLink]="n.link">{{ 'notifications.openRelated' | t }}</a></div>
        }
      </section>
    }
  `,
  styles: [`
    .detail { display: grid; gap: 12px; }
    .body { margin: 0; font-size: 1.02rem; line-height: 1.55; white-space: pre-line; }
    dl { display: grid; grid-template-columns: max-content 1fr; gap: 4px 14px; margin: 0; color: #5b6b60; font-size: 0.88rem; }
    dd { margin: 0; }
  `],
})
export class NotificationDetailComponent implements OnInit {
  private readonly service = inject(NotificationsService);
  readonly notificationId = input.required<string>();

  protected readonly item = signal<AppNotification | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);

  ngOnInit(): void {
    this.service.get(this.notificationId()).subscribe({
      next: (item) => {
        this.item.set(item);
        this.loading.set(false);
        if (!item.readAt) this.service.markRead(item.notificationId).subscribe({ next: (read) => this.item.set(read), error: () => undefined });
      },
      error: () => {
        this.loading.set(false);
        this.error.set(translate('notifications.notFound'));
      },
    });
  }

  protected categoryLabel(category: string): string {
    const key = `notifications.categories.${category}`;
    const text = translate(key);
    return text === key ? category : text;
  }
}
