import { DatePipe } from '@angular/common';
import { Component, inject, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslatePipe } from '../../../core/i18n/translate.pipe';
import { translate } from '../../../core/i18n/translation.service';
import { ConnectivityService } from '../../../core/pwa/connectivity.service';
import { ToastService } from '../../../core/pwa/toast.service';
import { EmptyStateComponent, LoadingStateComponent } from '../../../shared/ui/state.components';
import { OfflineDraft, OfflineDraftService } from './offline-draft.service';

/** Drafts prepared on this device, their sync state, and what to do with drafts the server refused. */
@Component({
  selector: 'app-offline-drafts',
  imports: [DatePipe, RouterLink, TranslatePipe, EmptyStateComponent, LoadingStateComponent],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">{{ 'nav.orders' | t }}</p>
        <h1>{{ 'drafts.title' | t }}</h1>
        <p>{{ 'drafts.subtitle' | t }}</p>
      </div>
      <div class="ui-actions">
        <a class="ui-btn ui-btn-secondary" routerLink="/orders/new">{{ 'bottomNav.newOrder' | t }}</a>
        <button class="ui-btn" type="button" [disabled]="syncing() || !connectivity.online() || !drafts.pendingCount()" (click)="sync()">
          {{ syncing() ? ('pwa.syncing' | t) : ('drafts.syncNow' | t) }}
        </button>
      </div>
    </header>

    @if (!connectivity.online()) { <p class="ui-alert ui-alert-info" role="status">{{ 'pwa.offlineBanner' | t }}</p> }

    <section class="ui-card">
      @if (loading()) {
        <app-loading-state [skeletonRows]="3" />
      } @else if (!drafts.drafts().length) {
        <app-empty-state icon="✎" [title]="'drafts.empty' | t" [message]="'offline.drafts' | t">
          <a class="ui-btn" routerLink="/orders/new">{{ 'bottomNav.newOrder' | t }}</a>
        </app-empty-state>
      } @else {
        <ul class="drafts">
          @for (draft of drafts.drafts(); track draft.clientDraftId) {
            <li [class]="'draft ' + draft.status">
              <div class="main">
                <strong>{{ draft.customerLabel }}</strong>
                <span class="ui-muted">{{ draft.lineLabels.length }} {{ 'drafts.items' | t }} · {{ draft.createdAt | date: 'short' }}</span>
                <span class="lines">{{ draft.lineLabels.join(', ') }}</span>
                @if (draft.error) { <span class="ui-error" role="alert">{{ draft.error }}</span> }
              </div>
              <div class="side">
                <span class="ui-badge" [class.ok]="draft.status === 'synced'" [class.bad]="draft.status === 'failed'">{{ ('drafts.statuses.' + draft.status) | t }}</span>
                @if (draft.orderId) {
                  <a class="ui-btn ui-btn-secondary" [routerLink]="['/orders', draft.orderId]">{{ 'drafts.openOrder' | t }} {{ draft.orderNumber }}</a>
                }
                @if (draft.status !== 'syncing') {
                  <button class="ui-btn ui-btn-secondary" type="button" (click)="discard(draft)">{{ 'common.discard' | t }}</button>
                }
              </div>
            </li>
          }
        </ul>
      }
    </section>
  `,
  styles: [`
    .drafts { display: grid; gap: 10px; margin: 0; padding: 0; list-style: none; }
    .draft { display: flex; flex-wrap: wrap; justify-content: space-between; gap: 12px; padding: 14px; border: 1px solid #e3e9e2; border-radius: 14px; }
    .draft.failed { border-color: #e5c4c1; background: #fffaf9; }
    .draft.synced { opacity: 0.85; }
    .main { display: grid; gap: 3px; min-width: 0; flex: 1 1 260px; }
    .lines { overflow: hidden; color: #4a5a50; font-size: 0.86rem; text-overflow: ellipsis; white-space: nowrap; }
    .side { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; }
    .ui-badge.ok { color: #1f6b45; background: #e3f3e9; }
    .ui-badge.bad { color: #8d3a35; background: #fbe9e7; }
  `],
})
export class OfflineDraftsComponent implements OnInit {
  protected readonly drafts = inject(OfflineDraftService);
  protected readonly connectivity = inject(ConnectivityService);
  private readonly toasts = inject(ToastService);
  protected readonly loading = signal(true);
  protected readonly syncing = signal(false);

  async ngOnInit(): Promise<void> {
    await this.drafts.load();
    this.loading.set(false);
  }

  protected async sync(): Promise<void> {
    this.syncing.set(true);
    try {
      const count = await this.drafts.sync();
      if (count) this.toasts.show(translate('pwa.synced', { count }), { tone: 'success' });
    } finally {
      this.syncing.set(false);
    }
  }

  protected async discard(draft: OfflineDraft): Promise<void> {
    if (draft.status !== 'synced' && !confirm(translate('drafts.discardConfirm'))) return;
    await this.drafts.discard(draft.clientDraftId);
  }
}
