import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { apiErrorMessage } from '../../billing/billing.models';
import { areaLabels, ReportCatalogue, ReportPermissions } from '../reports.models';
import { ReportsService } from '../reports.service';

/** Every report the user may open, grouped by business area. */
@Component({
  selector: 'app-report-catalogue',
  imports: [RouterLink],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">Reports</p>
        <h1>Business reports</h1>
        <p>Sales, orders, payments, customers, products, stock and returns, from your invoices and payments.</p>
      </div>
      @if (canExport()) { <a class="ui-btn ui-btn-secondary" routerLink="/reports/exports">My exports</a> }
    </header>

    @if (error()) {
      <p class="ui-alert" role="alert">{{ error() }} <button class="ui-btn ui-btn-secondary" type="button" (click)="load()">Retry</button></p>
    } @else if (catalogue(); as c) {
      @if (!c.reports.length) {
        <section class="ui-card"><div class="ui-empty"><strong>No reports are available to you.</strong>Ask the owner for access to the data you need.</div></section>
      }
      @for (group of groups(); track group.area) {
        <section class="ui-card">
          <h2>{{ group.label }}</h2>
          <ul class="report-list">
            @for (report of group.reports; track report.key) {
              <li>
                <a [routerLink]="['/reports', report.key]">{{ report.title }}</a>
                <span>{{ report.description }}</span>
              </li>
            }
          </ul>
        </section>
      }
      @if (!c.inventoryEnabled) {
        <p class="ui-muted">Inventory reports appear once inventory management is turned on for {{ c.shopName }}.</p>
      }
    } @else {
      <p class="ui-muted" aria-live="polite">Loading reports…</p>
    }
  `,
  styles: [`
    .report-list { display: grid; grid-template-columns: repeat(auto-fill, minmax(260px, 1fr)); gap: 12px 24px; margin: 12px 0 0; padding: 0; list-style: none; }
    .report-list li { display: grid; gap: 2px; }
    .report-list a { color: #176b4d; font-weight: 700; text-decoration: none; }
    .report-list a:hover { text-decoration: underline; }
    .report-list span { color: #6c7a71; font-size: .84rem; }
  `],
})
export class ReportCatalogueComponent {
  private readonly service = inject(ReportsService);
  private readonly auth = inject(AuthenticationService);

  protected readonly catalogue = signal<ReportCatalogue | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly canExport = computed(() => this.auth.hasPermission(ReportPermissions.export));
  protected readonly groups = computed(() => {
    const c = this.catalogue();
    if (!c) return [];
    return c.areas.map((area) => ({ area, label: areaLabels[area] ?? area, reports: c.reports.filter((r) => r.area === area) }));
  });

  constructor() {
    this.load();
  }

  protected load(): void {
    this.error.set(null);
    this.service.refreshCatalogue();
    this.service.catalogue().subscribe({
      next: (value) => this.catalogue.set(value),
      error: (error: unknown) => this.error.set(apiErrorMessage(error, 'The reports could not be loaded.')),
    });
  }
}
