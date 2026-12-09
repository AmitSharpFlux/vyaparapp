import { Component, computed, input, signal } from '@angular/core';
import { formatCompactMoney, formatMoney, formatQuantity } from '../reports.models';

export type ChartValueType = 'money' | 'quantity' | 'count';

export interface ChartPoint {
  key: string;
  label: string;
  value: number;
  /** Optional secondary figure shown in the tooltip (for example invoices or orders). */
  count?: number;
}

function formatValue(type: ChartValueType, value: number): string {
  return type === 'money' ? formatMoney(value) : type === 'quantity' ? formatQuantity(value) : String(value);
}

/**
 * Horizontal bars for one measure across categories (magnitude by length). Category names sit beside the bars and
 * every value is printed at the bar end, so nothing depends on colour; hover or focus shows the detail.
 */
@Component({
  selector: 'app-bar-chart',
  template: `
    <figure class="chart" [attr.aria-label]="label()">
      @if (bars().length) {
        <ul class="bars" role="list">
          @for (bar of bars(); track bar.key) {
            <li class="bar-row" tabindex="0" (mouseenter)="active.set(bar.key)" (mouseleave)="active.set(null)"
                (focus)="active.set(bar.key)" (blur)="active.set(null)">
              <span class="bar-label" [title]="bar.label">{{ bar.label }}</span>
              <span class="bar-track">
                <span class="bar" [style.width.%]="bar.width"></span>
                @if (active() === bar.key) {
                  <span class="chart-tooltip" role="status">
                    <strong>{{ bar.label }}</strong>
                    {{ bar.text }}@if (bar.count !== undefined && countLabel()) { · {{ bar.count }} {{ countLabel() }} }
                  </span>
                }
              </span>
              <span class="bar-value">{{ bar.text }}</span>
            </li>
          }
        </ul>
        @if (hidden() > 0) { <figcaption class="chart-note">Showing the top {{ bars().length }}; {{ hidden() }} more in the table.</figcaption> }
      } @else {
        <p class="chart-empty">Nothing to chart for this period.</p>
      }
    </figure>
  `,
  styleUrl: './report-charts.scss',
})
export class BarChartComponent {
  readonly points = input.required<ChartPoint[]>();
  readonly valueType = input<ChartValueType>('money');
  readonly label = input('Chart');
  readonly countLabel = input<string | null>(null);
  readonly limit = input(10);

  protected readonly active = signal<string | null>(null);
  protected readonly hidden = computed(() => Math.max(0, this.points().length - this.limit()));
  protected readonly bars = computed(() => {
    const points = this.points().slice(0, this.limit());
    const max = Math.max(0, ...points.map((p) => p.value));
    return points.map((p) => ({
      ...p,
      width: max > 0 ? Math.max(0, (p.value / max) * 100) : 0,
      text: formatValue(this.valueType(), p.value),
    }));
  });
}

/**
 * One measure over time as a line with a light area beneath. A crosshair and tooltip follow the pointer (or the
 * arrow keys); the same figures are available as a table beneath the chart.
 */
@Component({
  selector: 'app-line-chart',
  template: `
    <figure class="chart" [attr.aria-label]="label()">
      @if (geometry(); as g) {
        <div class="line-wrap" tabindex="0" (keydown)="step($event)" (mouseleave)="active.set(null)" (blur)="active.set(null)">
          <svg [attr.viewBox]="'0 0 ' + width + ' ' + height" class="line-svg" role="img" [attr.aria-label]="label()">
            @for (tick of g.ticks; track tick.y) {
              <line class="grid" [attr.x1]="left" [attr.x2]="width - right" [attr.y1]="tick.y" [attr.y2]="tick.y" />
              <text class="axis" [attr.x]="left - 8" [attr.y]="tick.y + 4" text-anchor="end">{{ tick.text }}</text>
            }
            <path class="area" [attr.d]="g.area" />
            <path class="line" [attr.d]="g.line" />
            @for (point of g.points; track point.key; let i = $index) {
              @if (point.showLabel) {
                <text class="axis" [attr.x]="point.x" [attr.y]="height - 6" [attr.text-anchor]="i === 0 ? 'start' : i === g.points.length - 1 ? 'end' : 'middle'">{{ point.label }}</text>
              }
              <rect class="hit" [attr.x]="point.x - g.slot / 2" [attr.y]="top" [attr.width]="g.slot" [attr.height]="plotBottom - top"
                    (mouseenter)="active.set(i)" />
            }
            @if (activePoint(); as p) {
              <line class="crosshair" [attr.x1]="p.x" [attr.x2]="p.x" [attr.y1]="top" [attr.y2]="plotBottom" />
              <circle class="marker" [attr.cx]="p.x" [attr.cy]="p.y" r="4.5" />
            }
            @if (g.points.length === 1) {
              <circle class="marker" [attr.cx]="g.points[0].x" [attr.cy]="g.points[0].y" r="4.5" />
            }
          </svg>
          @if (activePoint(); as p) {
            <div class="chart-tooltip line-tooltip" role="status" [style.left.%]="(p.x / width) * 100">
              <strong>{{ p.label }}</strong>
              {{ p.text }}@if (p.count !== undefined && countLabel()) { · {{ p.count }} {{ countLabel() }} }
            </div>
          }
        </div>
        <details class="chart-table">
          <summary>Show as table</summary>
          <table class="ui-table">
            <thead><tr><th scope="col">Period</th><th scope="col" class="ui-num">Value</th>@if (countLabel()) { <th scope="col" class="ui-num">{{ countLabel() }}</th> }</tr></thead>
            <tbody>
              @for (point of g.points; track point.key) {
                <tr><td>{{ point.label }}</td><td class="ui-num">{{ point.text }}</td>@if (countLabel()) { <td class="ui-num">{{ point.count ?? '—' }}</td> }</tr>
              }
            </tbody>
          </table>
        </details>
      } @else {
        <p class="chart-empty">Nothing to chart for this period.</p>
      }
    </figure>
  `,
  styleUrl: './report-charts.scss',
})
export class LineChartComponent {
  readonly points = input.required<ChartPoint[]>();
  readonly valueType = input<ChartValueType>('money');
  readonly label = input('Trend');
  readonly countLabel = input<string | null>(null);

  protected readonly width = 640;
  protected readonly height = 220;
  protected readonly left = 64;
  protected readonly right = 12;
  protected readonly top = 12;
  protected readonly plotBottom = 190;
  protected readonly active = signal<number | null>(null);

  protected readonly geometry = computed(() => {
    const points = this.points();
    if (!points.length) return null;
    const type = this.valueType();
    const max = niceMax(Math.max(0, ...points.map((p) => p.value)));
    const plotWidth = this.width - this.left - this.right;
    const slot = points.length > 1 ? plotWidth / (points.length - 1) : plotWidth;
    const x = (i: number) => (points.length > 1 ? this.left + i * slot : this.left + plotWidth / 2);
    const y = (v: number) => this.plotBottom - (max > 0 ? (v / max) * (this.plotBottom - this.top) : 0);
    const labelEvery = Math.max(1, Math.ceil(points.length / 6));
    const placed = points.map((p, i) => ({
      ...p,
      x: x(i),
      y: y(p.value),
      text: formatValue(type, p.value),
      showLabel: i === 0 || i === points.length - 1 || (i % labelEvery === 0 && i < points.length - labelEvery / 2),
    }));
    const line = placed.map((p, i) => `${i === 0 ? 'M' : 'L'}${p.x.toFixed(1)},${p.y.toFixed(1)}`).join(' ');
    const area = `${line} L${placed[placed.length - 1].x.toFixed(1)},${this.plotBottom} L${placed[0].x.toFixed(1)},${this.plotBottom} Z`;
    const ticks = [0, 0.25, 0.5, 0.75, 1].map((f) => ({
      y: y(max * f),
      text: type === 'money' ? formatCompactMoney(max * f) : formatQuantity(Math.round(max * f * 100) / 100),
    }));
    return { points: placed, line, area, ticks, slot: Math.max(slot, 8) };
  });

  protected readonly activePoint = computed(() => {
    const index = this.active();
    const g = this.geometry();
    return index === null || !g ? null : g.points[index] ?? null;
  });

  protected step(event: KeyboardEvent): void {
    const count = this.geometry()?.points.length ?? 0;
    if (!count) return;
    const current = this.active() ?? (event.key === 'ArrowLeft' ? count : -1);
    if (event.key === 'ArrowRight') this.active.set(Math.min(count - 1, current + 1));
    else if (event.key === 'ArrowLeft') this.active.set(Math.max(0, current - 1));
    else return;
    event.preventDefault();
  }
}

/** A rounded axis maximum (1, 2, 2.5 or 5 times a power of ten) so gridlines land on readable values. */
export function niceMax(value: number): number {
  if (value <= 0) return 0;
  const power = Math.pow(10, Math.floor(Math.log10(value)));
  for (const step of [1, 2, 2.5, 5, 10]) {
    if (step * power >= value) return step * power;
  }
  return 10 * power;
}
