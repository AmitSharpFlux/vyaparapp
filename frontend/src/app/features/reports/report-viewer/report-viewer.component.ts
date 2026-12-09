import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, ParamMap, Router, RouterLink } from '@angular/router';
import { combineLatest, debounceTime, distinctUntilChanged, of, Subject, switchMap } from 'rxjs';
import { apiErrorMessage } from '../../billing/billing.models';
import { saveBlob } from '../../billing/pdf-download';
import { ProductCategory } from '../../categories/product-category.models';
import { ProductCategoryService } from '../../categories/product-category.service';
import { CustomerListItem } from '../../customers/customer.models';
import { CustomerService } from '../../customers/customer.service';
import { Warehouse } from '../../inventory/inventory.models';
import { InventoryService } from '../../inventory/inventory.service';
import { ProductSku } from '../../products/product-sku.models';
import { SkuPickerComponent } from '../../products/sku-picker/sku-picker.component';
import {
  areaLabels,
  codeLabel,
  ExportFormat,
  formatCell,
  formatDate,
  isNumeric,
  ReportColumn,
  ReportCriteria,
  ReportDefinition,
  ReportTable,
  statusOptions,
} from '../reports.models';
import { ReportsService } from '../reports.service';
import { BarChartComponent, ChartPoint, ChartValueType, LineChartComponent } from '../shared/report-charts.component';
import { PeriodFilterComponent, PeriodSelection } from '../shared/period-filter.component';

/** Query-string keys the viewer keeps in the URL (shareable, survives refresh). */
const urlKeys = ['preset', 'from', 'to', 'customerId', 'customerName', 'productId', 'productSkuId', 'productLabel', 'categoryId',
  'warehouseId', 'status', 'groupBy', 'segment', 'bulkOnly', 'sort', 'descending', 'page', 'pageSize'] as const;

/**
 * Runs any report from the catalogue: only the filters the report supports are shown, sorting and paging happen on
 * the server, totals cover every matching row, and exports use exactly the filters on screen.
 */
@Component({
  selector: 'app-report-viewer',
  imports: [FormsModule, RouterLink, PeriodFilterComponent, BarChartComponent, LineChartComponent, SkuPickerComponent],
  templateUrl: './report-viewer.component.html',
  styleUrl: './report-viewer.component.scss',
})
export class ReportViewerComponent {
  private readonly service = inject(ReportsService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly customers = inject(CustomerService);
  private readonly categories = inject(ProductCategoryService);
  private readonly inventory = inject(InventoryService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly definition = signal<ReportDefinition | null>(null);
  protected readonly table = signal<ReportTable | null>(null);
  protected readonly params = signal<Record<string, string>>({});
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly exporting = signal<ExportFormat | null>(null);
  protected readonly exportMessage = signal<string | null>(null);
  protected readonly categoryOptions = signal<ProductCategory[]>([]);
  protected readonly warehouseOptions = signal<Warehouse[]>([]);
  protected readonly customerMatches = signal<CustomerListItem[]>([]);
  protected readonly pickingProduct = signal(false);
  protected customerSearch = '';
  private readonly customerTerms = new Subject<string>();

  protected readonly areaLabel = computed(() => areaLabels[this.definition()?.area ?? ''] ?? 'Reports');
  protected readonly has = (filter: string) => this.definition()?.filters.includes(filter) ?? false;
  protected readonly statuses = computed(() => statusOptions[this.definition()?.key ?? ''] ?? []);
  protected readonly period = computed<PeriodSelection>(() => {
    const p = this.params();
    const d = this.definition();
    const fallback = d?.defaultRange === 'month' ? 'this_month' : 'all';
    return { preset: p['preset'] ?? (p['from'] || p['to'] ? 'custom' : fallback), from: p['from'], to: p['to'] };
  });
  protected readonly periodText = computed(() => {
    const t = this.table();
    if (!t || (!t.from && !t.to)) return this.definition()?.defaultRange === 'none' ? 'Current position' : 'All dates';
    if (t.from && t.to) return t.from === t.to ? formatDate(t.from) : `${formatDate(t.from)} – ${formatDate(t.to)}`;
    return t.to ? `Up to ${formatDate(t.to)}` : `From ${formatDate(t.from!)}`;
  });
  protected readonly chart = computed(() => {
    const t = this.table();
    if (!t?.chart || !t.rows.length) return null;
    const valueKey = t.chart.valueKeys[0];
    const column = t.columns.find((c) => c.key === valueKey);
    const labelColumn = t.columns.find((c) => c.key === t.chart!.labelKey);
    if (!column || !labelColumn) return null;
    const points: ChartPoint[] = t.rows.map((row, i) => ({
      key: String(i),
      label: formatCell(labelColumn, row[labelColumn.key]),
      value: Number(row[valueKey] ?? 0),
    }));
    const type: ChartValueType = column.type === 'money' ? 'money' : column.type === 'quantity' ? 'quantity' : 'count';
    // Trends read left to right in time; other charts rank by value.
    return t.chart.type === 'line'
      ? { kind: 'line' as const, points: this.chronological(t, points), type, label: `${column.label} by ${labelColumn.label.toLowerCase()}` }
      : { kind: 'bar' as const, points: [...points].sort((a, b) => b.value - a.value), type, label: `${column.label} by ${labelColumn.label.toLowerCase()}` };
  });

  protected readonly hasTotals = computed(() => Object.keys(this.table()?.totals ?? {}).length > 0);
  protected readonly cell = formatCell;
  protected readonly numeric = isNumeric;
  protected readonly label = codeLabel;

  constructor() {
    // The catalogue depends on the active shop and permissions, so fetch it fresh when the viewer opens.
    this.service.refreshCatalogue();
    combineLatest([this.route.paramMap, this.route.queryParamMap])
      .pipe(
        switchMap(([paramMap, query]) => {
          this.params.set(this.readParams(query));
          return combineLatest([of(paramMap.get('key') ?? ''), this.service.catalogue()]);
        }),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: ([key, catalogue]) => {
          const definition = catalogue.reports.find((r) => r.key === key) ?? null;
          this.definition.set(definition);
          if (!definition) {
            this.error.set('This report is not available to you in this shop.');
            return;
          }
          this.loadOptions(definition);
          this.run();
        },
        error: (error: unknown) => this.error.set(apiErrorMessage(error, 'The report could not be loaded.')),
      });

    this.customerTerms
      .pipe(
        debounceTime(250),
        distinctUntilChanged(),
        switchMap((term) => (term.trim().length < 2 ? of(null) : this.customers.search({ search: term.trim(), scope: 'shop', pageSize: 8 }))),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({ next: (result) => this.customerMatches.set(result?.items ?? []), error: () => this.customerMatches.set([]) });
  }

  // ---------- filters ----------

  protected setPeriod(selection: PeriodSelection): void {
    this.update({ preset: selection.preset, from: selection.from ?? null, to: selection.to ?? null });
  }

  protected setFilter(key: string, value: string | boolean | null): void {
    this.update({ [key]: value === '' || value === false ? null : String(value) });
  }

  protected searchCustomers(term: string): void {
    this.customerTerms.next(term);
  }

  protected chooseCustomer(customer: CustomerListItem): void {
    this.customerSearch = '';
    this.customerMatches.set([]);
    this.update({ customerId: customer.customerId, customerName: customer.customerName });
  }

  protected chooseProduct(sku: ProductSku): void {
    this.pickingProduct.set(false);
    // The narrowest filter the report supports: the SKU itself, otherwise its product.
    if (this.has('productSkuId')) this.update({ productSkuId: sku.productSkuId, productId: null, productLabel: `${sku.skuCode} · ${sku.product.productName}` });
    else this.update({ productId: sku.product.productId, productSkuId: null, productLabel: sku.product.productName });
  }

  protected clear(...keys: string[]): void {
    this.update(Object.fromEntries(keys.map((k) => [k, null])));
  }

  protected sortBy(column: ReportColumn): void {
    const t = this.table();
    if (!column.sortable || !t) return;
    const descending = t.sort === column.key ? !t.descending : isNumeric(column) || column.type === 'date' || column.type === 'datetime';
    this.update({ sort: column.key, descending: String(descending) }, false);
  }

  protected goTo(page: number): void {
    this.update({ page: String(page) }, false);
  }

  protected setPageSize(size: string): void {
    this.update({ pageSize: size });
  }

  protected ariaSort(column: ReportColumn): 'ascending' | 'descending' | 'none' {
    const t = this.table();
    return t?.sort === column.key ? (t.descending ? 'descending' : 'ascending') : 'none';
  }

  // ---------- export ----------

  protected export(format: ExportFormat): void {
    const d = this.definition();
    if (!d) return;
    this.exporting.set(format);
    this.exportMessage.set(null);
    this.service.export(d.key, format, this.criteria()).subscribe({
      next: (result) => {
        this.exporting.set(null);
        if (result.kind === 'file') saveBlob(result.blob, result.fileName);
        else this.exportMessage.set(`This export is large, so it is being prepared in the background (${result.export.format.toUpperCase()}).`);
      },
      error: (error: unknown) => {
        this.exporting.set(null);
        this.exportMessage.set(apiErrorMessage(error, 'The export could not be created.'));
      },
    });
  }

  // ---------- internals ----------

  protected run(): void {
    const d = this.definition();
    if (!d) return;
    this.loading.set(true);
    this.error.set(null);
    this.service.run(d.key, this.criteria()).subscribe({
      next: (value) => {
        this.table.set(value);
        this.loading.set(false);
      },
      error: (error: unknown) => {
        this.loading.set(false);
        this.error.set(apiErrorMessage(error, 'The report could not be run.'));
      },
    });
  }

  private criteria(): ReportCriteria {
    const p = this.params();
    const d = this.definition();
    const preset = p['preset'] === 'custom' ? 'custom' : p['preset'];
    return {
      preset: d?.filters.includes('dates') ? preset : undefined,
      from: p['from'],
      to: p['to'],
      customerId: p['customerId'],
      productId: p['productId'],
      productSkuId: p['productSkuId'],
      categoryId: p['categoryId'],
      warehouseId: p['warehouseId'],
      status: p['status'],
      groupBy: p['groupBy'],
      segment: p['segment'],
      bulkOnly: p['bulkOnly'] === 'true' ? true : undefined,
      sort: p['sort'],
      descending: p['descending'] === undefined ? undefined : p['descending'] === 'true',
      page: Number(p['page'] ?? 1),
      pageSize: Number(p['pageSize'] ?? 50),
    };
  }

  private update(changes: Record<string, string | null>, resetPage = true): void {
    const next: Record<string, string | null> = { ...changes };
    if (resetPage) next['page'] = null;
    void this.router.navigate([], { relativeTo: this.route, queryParams: next, queryParamsHandling: 'merge' });
  }

  private readParams(query: ParamMap): Record<string, string> {
    const values: Record<string, string> = {};
    for (const key of urlKeys) {
      const value = query.get(key);
      if (value !== null && value !== '') values[key] = value;
    }
    return values;
  }

  private loadOptions(definition: ReportDefinition): void {
    if (definition.filters.includes('categoryId') && !this.categoryOptions().length) {
      this.categories.list({ isActive: true }).subscribe({ next: (items) => this.categoryOptions.set(items), error: () => undefined });
    }
    if (definition.filters.includes('warehouseId') && !this.warehouseOptions().length) {
      this.inventory.warehouses(true).subscribe({ next: (items) => this.warehouseOptions.set(items), error: () => undefined });
    }
  }

  /** Line charts plot the visible rows oldest first, whatever the table's sort. */
  private chronological(t: ReportTable, points: ChartPoint[]): ChartPoint[] {
    const dateColumn = t.columns.find((c) => c.type === 'date' || c.type === 'datetime');
    if (!dateColumn) return points;
    return t.rows
      .map((row, i) => ({ when: String(row[dateColumn.key] ?? ''), point: points[i] }))
      .sort((a, b) => a.when.localeCompare(b.when))
      .map((x) => x.point);
  }
}
