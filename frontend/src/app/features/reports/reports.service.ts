import { HttpClient, HttpResponse } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { from, map, Observable, of, shareReplay, switchMap } from 'rxjs';
import { environment } from '../../../environments/environment';
import { toQueryParams } from '../billing/billing.models';
import { fileNameFrom } from '../customers/customer.service';
import {
  DashboardResponse,
  ExportFormat,
  ExportResult,
  PagedResult,
  ReportCatalogue,
  ReportCriteria,
  ReportExport,
  ReportTable,
} from './reports.models';

@Injectable({ providedIn: 'root' })
export class ReportsService {
  private readonly http = inject(HttpClient);
  private readonly api = environment.apiBaseUrl;
  private catalogueRequest: Observable<ReportCatalogue> | null = null;

  dashboard(criteria: { preset?: string; from?: string; to?: string }): Observable<DashboardResponse> {
    return this.http.get<DashboardResponse>(`${this.api}/dashboard`, { params: toQueryParams(criteria) });
  }

  /** The reports this user may open in the active shop (kept for the session; call refreshCatalogue after a shop switch). */
  catalogue(): Observable<ReportCatalogue> {
    this.catalogueRequest ??= this.http.get<ReportCatalogue>(`${this.api}/reports`).pipe(shareReplay({ bufferSize: 1, refCount: false }));
    return this.catalogueRequest;
  }

  refreshCatalogue(): void {
    this.catalogueRequest = null;
  }

  run(key: string, criteria: ReportCriteria): Observable<ReportTable> {
    return this.http.get<ReportTable>(`${this.api}/reports/${encodeURIComponent(key)}`, { params: toQueryParams(criteria) });
  }

  /** Small exports download at once; large ones answer 202 and are built in the background. */
  export(key: string, format: ExportFormat, criteria: ReportCriteria): Observable<ExportResult> {
    const { page: _page, pageSize: _pageSize, ...filters } = criteria;
    return this.http
      .get(`${this.api}/reports/${encodeURIComponent(key)}/export`, {
        params: toQueryParams({ ...filters, format }),
        observe: 'response',
        responseType: 'blob',
      })
      .pipe(switchMap((response) => this.toResult(response, `${key}.${format}`)));
  }

  exports(page = 1, pageSize = 20): Observable<PagedResult<ReportExport>> {
    return this.http.get<PagedResult<ReportExport>>(`${this.api}/reports/exports`, { params: { page, pageSize } });
  }

  exportStatus(reportExportId: string): Observable<ReportExport> {
    return this.http.get<ReportExport>(`${this.api}/reports/exports/${reportExportId}`);
  }

  download(item: ReportExport): Observable<{ blob: Blob; fileName: string }> {
    return this.http
      .get(`${this.api}/reports/exports/${item.reportExportId}/download`, { observe: 'response', responseType: 'blob' })
      .pipe(map((response) => ({
        blob: response.body ?? new Blob(),
        fileName: fileNameFrom(response.headers.get('Content-Disposition')) ?? item.fileName ?? `report.${item.format}`,
      })));
  }

  private toResult(response: HttpResponse<Blob>, fallback: string): Observable<ExportResult> {
    const body = response.body ?? new Blob();
    // A queued export comes back as JSON with 202 Accepted.
    if (response.status === 202) {
      return from(body.text()).pipe(map((text): ExportResult => ({ kind: 'queued', export: JSON.parse(text) as ReportExport })));
    }
    return of({ kind: 'file', blob: body, fileName: fileNameFrom(response.headers.get('Content-Disposition')) ?? fallback });
  }
}
