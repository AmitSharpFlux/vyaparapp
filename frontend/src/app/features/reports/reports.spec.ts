import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AuthenticationService } from '../../core/auth/authentication.service';
import { DashboardComponent } from '../dashboard/dashboard.component';
import { codeLabel, DashboardResponse, formatCell, ReportColumn, ReportExport } from './reports.models';
import { ReportsService } from './reports.service';
import { BarChartComponent, niceMax } from './shared/report-charts.component';

const api = environment.apiBaseUrl;
const column = (type: ReportColumn['type']): ReportColumn => ({ key: 'x', label: 'X', type, sortable: true, total: false });

describe('report helpers', () => {
  it('formats cells by column type', () => {
    expect(formatCell(column('money'), 1234.5)).toBe('₹1,234.50');
    expect(formatCell(column('quantity'), 2.125)).toBe('2.125');
    expect(formatCell(column('count'), 3)).toBe('3');
    expect(formatCell(column('status'), 'partially_paid')).toBe('Partially paid');
    expect(formatCell(column('date'), '2026-12-08')).toContain('2026');
    expect(formatCell(column('text'), null)).toBe('—');
    expect(codeLabel('ready_for_collection')).toBe('Ready for collection');
  });

  it('rounds chart maxima to readable gridlines', () => {
    expect(niceMax(0)).toBe(0);
    expect(niceMax(7)).toBe(10);
    expect(niceMax(1800)).toBe(2000);
    expect(niceMax(230)).toBe(250);
    expect(niceMax(420)).toBe(500);
  });
});

describe('ReportsService', () => {
  let http: HttpTestingController;
  let service: ReportsService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
    service = TestBed.inject(ReportsService);
  });

  it('sends only the filters that are set', () => {
    service.run('sales.product', { preset: 'today', categoryId: 'c', customerId: undefined, page: 2, pageSize: 50 }).subscribe();
    const request = http.expectOne((r) => r.url === `${api}/reports/sales.product`);
    expect(request.request.params.keys().sort()).toEqual(['categoryId', 'page', 'pageSize', 'preset']);
    request.flush({});
  });

  it('returns small exports as a file and large ones as a queued export', async () => {
    const file = firstValueFrom(service.export('sales.product', 'csv', { preset: 'today', page: 3, pageSize: 25 }));
    const fileRequest = http.expectOne((r) => r.url === `${api}/reports/sales.product/export`);
    expect(fileRequest.request.params.get('format')).toBe('csv');
    expect(fileRequest.request.params.has('page')).toBe(false);
    fileRequest.flush(new Blob(['a,b']), { headers: { 'Content-Disposition': 'attachment; filename=sales-product-20261208-20261208.csv' } });
    const fileResult = await file;
    expect(fileResult.kind).toBe('file');
    expect(fileResult.kind === 'file' && fileResult.fileName).toBe('sales-product-20261208-20261208.csv');

    const queued = firstValueFrom(service.export('orders.list', 'xlsx', {}));
    const body: Partial<ReportExport> = { reportExportId: 'e1', status: 'queued', format: 'xlsx' };
    http.expectOne((r) => r.url === `${api}/reports/orders.list/export`)
      .flush(new Blob([JSON.stringify(body)], { type: 'application/json' }), { status: 202, statusText: 'Accepted' });
    const queuedResult = await queued;
    expect(queuedResult.kind === 'queued' && queuedResult.export.reportExportId).toBe('e1');
  });
});

describe('BarChartComponent', () => {
  it('labels every bar with its value and scales to the largest', () => {
    const fixture = TestBed.createComponent(BarChartComponent);
    fixture.componentRef.setInput('points', [
      { key: 'a', label: 'Cash', value: 300 },
      { key: 'b', label: 'UPI', value: 150 },
    ]);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const values = Array.from(element.querySelectorAll('.bar-value')).map((x) => x.textContent?.trim());
    expect(values).toEqual(['₹300.00', '₹150.00']);
    const widths = Array.from(element.querySelectorAll<HTMLElement>('.bar')).map((x) => x.style.width);
    expect(widths).toEqual(['100%', '50%']);
  });
});

describe('DashboardComponent', () => {
  let http: HttpTestingController;

  const response = (sections: Partial<DashboardResponse['data']>): DashboardResponse => ({
    shopId: 's', shopName: 'Report Kirana', preset: 'this_month', inventoryEnabled: false, canViewReports: true,
    data: {
      from: '2026-12-01', to: '2026-12-08', sales: null, orders: null, invoices: null, payments: null, customers: null,
      returns: null, inventory: null, approvals: null, salesTrend: [], salesTrendGrouping: 'day', ordersByStatus: [],
      topProducts: [], recentOrders: [], recentPayments: [], generatedAt: '2026-12-08T06:00:00Z', ...sections,
    },
  });

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: AuthenticationService, useValue: { hasPermission: () => true } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
  });

  it('shows the sales, payment and outstanding figures from the API and reloads for another period', async () => {
    const fixture = TestBed.createComponent(DashboardComponent);
    fixture.detectChanges();
    const first = http.expectOne((r) => r.url === `${api}/dashboard`);
    expect(first.request.params.get('preset')).toBe('this_month');
    first.flush(response({
      sales: { totalSales: 525, invoiceCount: 2, grossAmount: 500, discountAmount: 0, taxableAmount: 500, gstAmount: 25, adjustmentAmount: 0, returnsAmount: 105, netSales: 420, todaySales: 525, monthSales: 525 },
      payments: { received: 415, paymentCount: 2, creditApplied: 0, byMethod: [{ key: 'cash', label: 'Cash', value: 315, count: 1 }, { key: 'upi', label: 'UPI', value: 100, count: 1 }] },
      invoices: { totalInvoices: 2, paid: 1, partiallyPaid: 1, unpaid: 0, overdue: 0, cancelled: 1, outstandingAmount: 110, overdueAmount: 0, openInvoices: 1 },
      salesTrend: [{ key: '2026-12-08', label: '2026-12-08', value: 525, count: 2 }],
    }));
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const tiles = Array.from(element.querySelectorAll('.kpi')).map((x) => `${x.querySelector('h2')?.textContent?.trim()}: ${x.querySelector('.kpi-value')?.textContent?.trim()}`);
    expect(tiles).toEqual(['Sales: ₹525.00', 'Payments received: ₹415.00', 'Outstanding: ₹110.00', 'Invoices: 2']);
    expect(element.textContent).toContain('GST ₹25.00');
    expect(element.textContent).toContain('Net of returns');
    expect(element.textContent).not.toContain('Orders by status');
    expect(Array.from(element.querySelectorAll('.bar-label')).map((x) => x.textContent?.trim())).toContain('Cash');

    const select = element.querySelector('app-period-filter select') as HTMLSelectElement;
    select.value = 'yesterday';
    select.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    const second = http.expectOne((r) => r.url === `${api}/dashboard`);
    expect(second.request.params.get('preset')).toBe('yesterday');
    second.flush(response({}));
    fixture.detectChanges();
    await fixture.whenStable();
    expect(element.querySelectorAll('.kpi').length).toBe(0);
  });
});
