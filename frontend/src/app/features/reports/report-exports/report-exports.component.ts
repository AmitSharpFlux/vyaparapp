import { DatePipe } from '@angular/common';
import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { interval } from 'rxjs';
import { apiErrorMessage } from '../../billing/billing.models';
import { saveBlob } from '../../billing/pdf-download';
import { codeLabel, fileSize, PagedResult, ReportExport } from '../reports.models';
import { ReportsService } from '../reports.service';

/** The user's own report exports. Large exports are built in the background; this list refreshes while any is pending. */
@Component({
  selector: 'app-report-exports',
  imports: [DatePipe, RouterLink],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow"><a routerLink="/reports">Reports</a></p>
        <h1>My exports</h1>
        <p>Large exports are prepared in the background. Only you can download your exports.</p>
      </div>
      <button class="ui-btn ui-btn-secondary" type="button" (click)="load()">Refresh</button>
    </header>

    @if (error()) {
      <p class="ui-alert" role="alert">{{ error() }}</p>
    }
    @if (result(); as r) {
      <section class="ui-card">
        @if (r.items.length) {
          <table class="ui-table ui-table-stack">
            <thead><tr><th>Report</th><th>Format</th><th>Requested</th><th>Status</th><th class="ui-num">Rows</th><th class="ui-num">Size</th><th><span class="visually-hidden">Download</span></th></tr></thead>
            <tbody>
              @for (item of r.items; track item.reportExportId) {
                <tr>
                  <td><a [routerLink]="['/reports', item.reportKey]">{{ item.reportTitle }}</a></td>
                  <td data-label="Format">{{ item.format.toUpperCase() }}</td>
                  <td data-label="Requested">{{ item.requestedAt | date: 'medium' }}</td>
                  <td data-label="Status">
                    <span class="ui-badge" [class.ui-badge-gold]="item.status === 'queued' || item.status === 'processing'" [class.ui-badge-danger]="item.status === 'failed'">{{ label(item.status) }}</span>
                    @if (item.error) { <small class="export-error">{{ item.error }}</small> }
                  </td>
                  <td data-label="Rows" class="ui-num">{{ item.rowCount ?? '—' }}</td>
                  <td data-label="Size" class="ui-num">{{ size(item.sizeBytes) }}</td>
                  <td>
                    @if (item.status === 'completed') {
                      <button class="ui-btn ui-btn-secondary" type="button" (click)="download(item)" [disabled]="downloading() === item.reportExportId">Download</button>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
          @if (r.totalPages > 1) {
            <nav class="ui-pager" aria-label="Pages">
              <span>Page {{ r.page }} of {{ r.totalPages }}</span>
              <span class="ui-actions">
                <button class="ui-btn ui-btn-secondary" type="button" (click)="load(r.page - 1)" [disabled]="r.page <= 1">Previous</button>
                <button class="ui-btn ui-btn-secondary" type="button" (click)="load(r.page + 1)" [disabled]="r.page >= r.totalPages">Next</button>
              </span>
            </nav>
          }
        } @else {
          <div class="ui-empty"><strong>No exports yet.</strong>Use the CSV, Excel or PDF buttons on any report.</div>
        }
      </section>
    } @else if (!error()) {
      <p class="ui-muted" aria-live="polite">Loading exports…</p>
    }
  `,
  styles: [`
    .ui-eyebrow a { color: inherit; text-decoration: none; }
    .export-error { display: block; margin-top: 4px; color: #8d3a35; }
    .visually-hidden { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); }
  `],
})
export class ReportExportsComponent {
  private readonly service = inject(ReportsService);

  protected readonly result = signal<PagedResult<ReportExport> | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly downloading = signal<string | null>(null);
  protected readonly label = codeLabel;
  protected readonly size = fileSize;
  private page = 1;

  constructor() {
    this.load();
    // Poll gently while anything is still being built.
    interval(5000)
      .pipe(takeUntilDestroyed(inject(DestroyRef)))
      .subscribe(() => {
        if (this.result()?.items.some((x) => x.status === 'queued' || x.status === 'processing')) this.load(this.page);
      });
  }

  protected load(page = this.page): void {
    this.page = page;
    this.error.set(null);
    this.service.exports(page).subscribe({
      next: (value) => this.result.set(value),
      error: (error: unknown) => this.error.set(apiErrorMessage(error, 'Your exports could not be loaded.')),
    });
  }

  protected download(item: ReportExport): void {
    this.downloading.set(item.reportExportId);
    this.service.download(item).subscribe({
      next: (file) => {
        this.downloading.set(null);
        saveBlob(file.blob, file.fileName);
      },
      error: (error: unknown) => {
        this.downloading.set(null);
        this.error.set(apiErrorMessage(error, 'The file could not be downloaded.'));
      },
    });
  }
}
