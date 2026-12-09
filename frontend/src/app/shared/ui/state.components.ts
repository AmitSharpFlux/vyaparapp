import { Component, input, output } from '@angular/core';
import { TranslatePipe } from '../../core/i18n/translate.pipe';

/** Consistent "loading" state: a spinner and a short text, announced politely to screen readers. */
@Component({
  selector: 'app-loading-state',
  imports: [TranslatePipe],
  template: `
    <div class="loading" role="status" aria-live="polite">
      <span class="ui-spinner" aria-hidden="true"></span>
      <span>{{ message() || ('common.loading' | t) }}</span>
    </div>
    @if (skeletonRows() > 0) {
      @for (row of rows(); track row) { <span class="ui-skeleton" [style.width.%]="row" aria-hidden="true"></span> }
    }
  `,
  styles: [`.loading { display: flex; align-items: center; gap: 10px; padding: 12px 0; color: #5b6b60; }`],
})
export class LoadingStateComponent {
  readonly message = input<string | null>(null);
  readonly skeletonRows = input(0);

  protected rows(): number[] {
    return Array.from({ length: this.skeletonRows() }, (_, i) => 92 - ((i * 17) % 40));
  }
}

/** Consistent empty state: icon, title, explanation and optional actions (projected). */
@Component({
  selector: 'app-empty-state',
  imports: [TranslatePipe],
  template: `
    <div class="ui-empty">
      <span class="ui-empty-icon" aria-hidden="true">{{ icon() }}</span>
      <strong>{{ title() || ('common.emptyTitle' | t) }}</strong>
      @if (message()) { <p>{{ message() }}</p> }
      <div class="actions"><ng-content /></div>
    </div>
  `,
  styles: [`.actions:not(:empty) { display: flex; flex-wrap: wrap; justify-content: center; gap: 10px; margin-top: 12px; } p { margin: 4px 0 0; }`],
})
export class EmptyStateComponent {
  readonly icon = input('○');
  readonly title = input<string | null>(null);
  readonly message = input<string | null>(null);
}

/** Consistent error state with an optional retry button. */
@Component({
  selector: 'app-error-state',
  imports: [TranslatePipe],
  template: `
    <div class="ui-alert" role="alert">
      <strong>{{ title() || ('common.errorTitle' | t) }}</strong>
      @if (message()) { <span> — {{ message() }}</span> }
      @if (retryable()) {
        <button class="ui-btn ui-btn-secondary retry" type="button" (click)="retry.emit()">{{ 'common.retry' | t }}</button>
      }
    </div>
  `,
  styles: [`.retry { margin-left: 12px; } .ui-alert { display: flex; flex-wrap: wrap; align-items: center; gap: 6px; }`],
})
export class ErrorStateComponent {
  readonly title = input<string | null>(null);
  readonly message = input<string | null>(null);
  readonly retryable = input(true);
  readonly retry = output<void>();
}
