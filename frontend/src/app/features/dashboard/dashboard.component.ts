import { DatePipe } from '@angular/common';
import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthenticationService } from '../../core/auth/authentication.service';
import { apiErrorMessage } from '../billing/billing.models';
import { codeLabel, DashboardResponse, formatDate, formatMoney, formatQuantity, ReportPermissions } from '../reports/reports.models';
import { ReportsService } from '../reports/reports.service';
import { BarChartComponent, ChartPoint, LineChartComponent } from '../reports/shared/report-charts.component';
import { PeriodFilterComponent, PeriodSelection } from '../reports/shared/period-filter.component';

/**
 * Business overview for the active shop. Every figure comes from the API (issued invoices, recorded payments, orders,
 * returns and stock); sections the user may not see are simply absent.
 */
@Component({
  selector: 'app-dashboard',
  imports: [DatePipe, RouterLink, BarChartComponent, LineChartComponent, PeriodFilterComponent],
  templateUrl: './dashboard.component.html',
  styleUrl: './dashboard.component.scss',
})
export class DashboardComponent {
  private readonly service = inject(ReportsService);
  private readonly auth = inject(AuthenticationService);

  protected readonly selection = signal<PeriodSelection>({ preset: 'this_month' });
  protected readonly response = signal<DashboardResponse | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly allowed = computed(() => this.auth.hasPermission(ReportPermissions.dashboard));

  protected readonly data = computed(() => this.response()?.data ?? null);
  protected readonly periodText = computed(() => {
    const d = this.data();
    if (!d) return '';
    return d.from === d.to ? formatDate(d.from) : `${formatDate(d.from)} – ${formatDate(d.to)}`;
  });
  protected readonly trend = computed<ChartPoint[]>(() =>
    (this.data()?.salesTrend ?? []).map((p) => ({
      key: p.key,
      label: this.data()?.salesTrendGrouping === 'month'
        ? new Date(p.key + 'T00:00:00').toLocaleDateString('en-IN', { month: 'short', year: 'numeric' })
        : new Date(p.key + 'T00:00:00').toLocaleDateString('en-IN', { day: '2-digit', month: 'short' }),
      value: p.value,
      count: p.count,
    })));
  protected readonly orderStatuses = computed<ChartPoint[]>(() =>
    (this.data()?.ordersByStatus ?? [])
      .filter((p) => p.key !== 'draft')
      .map((p) => ({ key: p.key, label: codeLabel(p.key), value: p.count }))
      .sort((a, b) => b.value - a.value));
  protected readonly collections = computed<ChartPoint[]>(() =>
    (this.data()?.payments?.byMethod ?? []).map((p) => ({ key: p.key, label: p.label, value: p.value, count: p.count })));
  protected readonly topProducts = computed<ChartPoint[]>(() =>
    (this.data()?.topProducts ?? []).map((p) => ({ key: p.key, label: p.label, value: p.value })));
  protected readonly attention = computed(() => {
    const a = this.data()?.approvals;
    if (!a) return [];
    const d = this.data();
    return [
      d?.orders ? { label: 'orders awaiting confirmation', count: a.ordersPendingConfirmation, link: '/orders', query: { status: 'pending_confirmation' } } : null,
      d?.returns ? { label: 'returns awaiting approval', count: a.returnsPendingApproval, link: '/returns', query: { status: 'pending_approval' } } : null,
      d?.inventory ? { label: 'stock adjustments awaiting approval', count: a.adjustmentsPendingApproval, link: '/inventory/adjustments', query: { status: 'pending_approval' } } : null,
      d?.orders ? { label: 'bulk order changes requested', count: a.bulkAmendmentsPending, link: '/orders/bulk', query: {} } : null,
    ].filter((x): x is NonNullable<typeof x> => x !== null);
  });

  protected readonly money = formatMoney;
  protected readonly qty = formatQuantity;
  protected readonly label = codeLabel;

  constructor() {
    // Permissions may arrive after the shell renders; load once they allow it.
    effect(() => {
      if (this.allowed() && untracked(() => !this.response() && !this.loading())) untracked(() => this.load());
    });
  }

  protected choose(selection: PeriodSelection): void {
    this.selection.set(selection);
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.error.set(null);
    const s = this.selection();
    this.service.dashboard({ preset: s.preset, from: s.from, to: s.to }).subscribe({
      next: (value) => {
        this.response.set(value);
        this.loading.set(false);
      },
      error: (error: unknown) => {
        this.loading.set(false);
        this.error.set(apiErrorMessage(error, 'The dashboard could not be loaded.'));
      },
    });
  }
}
