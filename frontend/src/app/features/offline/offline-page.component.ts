import { Component, inject } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { TranslatePipe } from '../../core/i18n/translate.pipe';

/** Shown when a page cannot be opened because its code has not been saved on this device and there is no connection. */
@Component({
  selector: 'app-offline-page',
  imports: [RouterLink, TranslatePipe],
  template: `
    <main class="offline ui-card">
      <img src="icons/icon-192x192.png" alt="" width="72" height="72" />
      <h1>{{ 'offline.title' | t }}</h1>
      <p>{{ 'offline.body' | t }}</p>
      <p class="ui-muted">{{ 'offline.available' | t }}</p>
      <ul>
        <li>{{ 'offline.browse' | t }}</li>
        <li>{{ 'offline.drafts' | t }}</li>
        <li>{{ 'offline.notifications' | t }}</li>
      </ul>
      <div class="ui-actions">
        <button class="ui-btn" type="button" (click)="retry()">{{ 'offline.tryAgain' | t }}</button>
        <a class="ui-btn ui-btn-secondary" routerLink="/">{{ 'offline.goHome' | t }}</a>
      </div>
    </main>
  `,
  styles: [`
    .offline { max-width: 520px; margin: 8vh auto; text-align: center; }
    .offline img { border-radius: 18px; }
    ul { display: inline-grid; gap: 4px; margin: 0 0 18px; padding-left: 18px; text-align: left; }
    .ui-actions { justify-content: center; }
  `],
})
export class OfflinePageComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  protected retry(): void {
    const from = this.route.snapshot.queryParamMap.get('from');
    // Only app-relative paths are followed.
    void this.router.navigateByUrl(from && from.startsWith('/') && !from.startsWith('//') ? from : '/');
  }
}
