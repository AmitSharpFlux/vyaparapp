import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { forkJoin } from 'rxjs';
import { AuthenticationService } from '../../core/auth/authentication.service';
import { apiErrorMessage } from '../billing/billing.models';
import { BackgroundEvent, BackgroundSummary, eventTypeLabels, NotificationPermissions, NotificationsService, statusLabels } from './notifications.service';

/** Background work of the current shop: queue health, recent failures and manual retry (background_jobs.view / .manage). */
@Component({
  selector: 'app-background-monitor',
  imports: [DatePipe, DecimalPipe],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">Business</p>
        <h1>Background jobs</h1>
        <p>Notifications, alerts and exports are processed in the background. Failed items are retried automatically; you can retry ones that gave up.</p>
      </div>
      <button class="ui-btn ui-btn-secondary" type="button" [disabled]="loading()" (click)="load()">Refresh</button>
    </header>

    @if (notice(); as message) { <p class="ui-alert ui-alert-success" role="status">{{ message }}</p> }
    @if (error(); as message) { <p class="ui-alert" role="alert">{{ message }}</p> }

    @if (summary(); as s) {
      <section class="tiles" aria-label="Summary">
        <div class="ui-card tile">
          <span class="ui-muted">Worker</span>
          <strong [class.bad]="!s.workerOnline">{{ s.workerOnline ? 'Online' : 'Offline' }}</strong>
          @if (!s.workerOnline) { <small>Work is queued and will run when the worker is back.</small> }
        </div>
        <div class="ui-card tile"><span class="ui-muted">Waiting</span><strong>{{ count('pending') + count('processing') }}</strong></div>
        <div class="ui-card tile"><span class="ui-muted">Retrying</span><strong>{{ count('failed') }}</strong></div>
        <div class="ui-card tile"><span class="ui-muted">Failed</span><strong [class.bad]="count('dead_letter') > 0">{{ count('dead_letter') }}</strong></div>
        <div class="ui-card tile">
          <span class="ui-muted">Done (24 h)</span><strong>{{ s.processedLast24Hours }}</strong>
          @if (s.averageDurationMs !== null) { <small>avg {{ s.averageDurationMs | number }} ms</small> }
        </div>
        <div class="ui-card tile"><span class="ui-muted">E-mails waiting / failed</span><strong>{{ s.pendingEmails }} / {{ s.failedEmails }}</strong></div>
      </section>
    }

    <section class="ui-card">
      <div class="toolbar">
        <h2>Events</h2>
        <label class="ui-field">Status
          <select [value]="status()" (change)="filter($any($event.target).value)">
            <option value="">All</option>
            @for (option of statuses; track option) { <option [value]="option">{{ label(option) }}</option> }
          </select>
        </label>
      </div>
      @if (loading()) {
        <p class="ui-muted" aria-live="polite">Loading…</p>
      } @else if (!events().length) {
        <p class="ui-muted">No background events{{ status() ? ' with this status' : '' }}.</p>
      } @else {
        <div class="ui-table-wrap">
          <table class="ui-table ui-table-stack">
            <thead><tr><th scope="col">Event</th><th scope="col">Status</th><th scope="col">Attempts</th><th scope="col">When</th><th scope="col">Details</th><th scope="col" aria-label="Actions"></th></tr></thead>
            <tbody>
              @for (event of events(); track event.outboxMessageId) {
                <tr>
                  <td>{{ type(event.eventType) }}</td>
                  <td><span class="ui-badge" [class.ui-badge-muted]="event.status === 'processed'">{{ label(event.status) }}</span></td>
                  <td>{{ event.attempts }}</td>
                  <td>{{ event.occurredAt | date: 'medium' }}</td>
                  <td>
                    @if (event.lastError && event.status !== 'processed') { <small class="error-text">{{ event.lastError }}</small> }
                    @if (event.status === 'failed' && event.nextAttemptAt) { <br /><small class="ui-muted">Next try {{ event.nextAttemptAt | date: 'shortTime' }}</small> }
                    @if (event.durationMs !== null && event.status === 'processed') { <small class="ui-muted">{{ event.durationMs }} ms</small> }
                  </td>
                  <td>
                    @if (canRetry() && (event.status === 'failed' || event.status === 'dead_letter')) {
                      <button class="ui-btn ui-btn-secondary" type="button" [disabled]="busy()" (click)="retry(event)">Retry</button>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
    </section>
  `,
  styles: [`
    .tiles { display: grid; grid-template-columns: repeat(auto-fit, minmax(150px, 1fr)); gap: 12px; margin-bottom: 16px; }
    .tiles .ui-card { margin: 0; }
    .tile { display: grid; gap: 4px; align-content: start; }
    .tile strong { font-size: 1.4rem; }
    .bad { color: #b3261e; }
    .toolbar { display: flex; align-items: end; justify-content: space-between; gap: 12px; flex-wrap: wrap; }
    .error-text { color: #8c1d18; word-break: break-word; }
  `],
})
export class BackgroundMonitorComponent {
  private readonly service = inject(NotificationsService);
  private readonly auth = inject(AuthenticationService);
  protected readonly canRetry = computed(() => this.auth.hasPermission(NotificationPermissions.backgroundManage));
  protected readonly statuses = ['pending', 'processing', 'processed', 'failed', 'dead_letter'];

  protected readonly summary = signal<BackgroundSummary | null>(null);
  protected readonly events = signal<BackgroundEvent[]>([]);
  protected readonly status = signal('');
  protected readonly loading = signal(true);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly notice = signal<string | null>(null);
  private readonly counts = computed(() => new Map((this.summary()?.byStatus ?? []).map((x) => [x.status, x.count])));

  constructor() {
    this.load();
  }

  protected count(status: string): number {
    return this.counts().get(status) ?? 0;
  }

  protected label(status: string): string {
    return statusLabels[status] ?? status;
  }

  protected type(eventType: string): string {
    return eventTypeLabels[eventType] ?? eventType;
  }

  protected filter(status: string): void {
    this.status.set(status);
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.error.set(null);
    forkJoin({ summary: this.service.backgroundSummary(), events: this.service.backgroundEvents(this.status()) }).subscribe({
      next: ({ summary, events }) => {
        this.summary.set(summary);
        this.events.set(events.items);
        this.loading.set(false);
      },
      error: (error: unknown) => {
        this.loading.set(false);
        this.error.set(apiErrorMessage(error, 'Background jobs could not be loaded.'));
      },
    });
  }

  protected retry(event: BackgroundEvent): void {
    this.busy.set(true);
    this.notice.set(null);
    this.service.retry(event.outboxMessageId).subscribe({
      next: (updated) => {
        this.busy.set(false);
        this.events.update((list) => list.map((x) => (x.outboxMessageId === updated.outboxMessageId ? updated : x)));
        this.notice.set(`${this.type(updated.eventType)} was queued again.`);
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.error.set(apiErrorMessage(error, 'The event could not be retried.'));
      },
    });
  }
}
