import { Component, computed, inject, input, OnInit, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { problemDetail } from '../../../shared/validation/form-validators';
import { DownloadedFile, saveFile } from '../../customers/customer.service';
import { formatMoney, PriceImportResult, PriceList, PricingPermissions } from '../pricing.models';
import { PriceListService } from '../price-list.service';

/** Import prices from CSV/Excel (check, then import with a reason, all or nothing) and export the list. */
@Component({
  selector: 'app-price-import',
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './price-import.component.html',
})
export class PriceImportComponent implements OnInit {
  readonly priceListId = input.required<string>();

  private readonly service = inject(PriceListService);
  private readonly auth = inject(AuthenticationService);
  protected readonly canImport = computed(() => this.auth.hasPermission(PricingPermissions.import));
  protected readonly canExport = computed(() => this.auth.hasPermission(PricingPermissions.export));
  protected readonly money = formatMoney;
  protected readonly list = signal<PriceList | null>(null);
  protected readonly file = signal<File | null>(null);
  protected readonly result = signal<PriceImportResult | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly reason = new FormControl('', { nonNullable: true });
  protected readonly includeUnpriced = signal(false);

  ngOnInit(): void {
    this.service.get(this.priceListId()).subscribe({ next: (l) => this.list.set(l), error: (e) => this.error.set(problemDetail(e)) });
  }

  protected onFile(event: Event): void {
    const selected = (event.target as HTMLInputElement).files?.[0] ?? null;
    this.result.set(null);
    this.error.set(null);
    if (selected && !/\.(csv|xlsx)$/i.test(selected.name)) {
      this.error.set('Choose a .csv or .xlsx file.');
      this.file.set(null);
      return;
    }
    if (selected && selected.size > 5 * 1024 * 1024) {
      this.error.set('The file is larger than 5 MB.');
      this.file.set(null);
      return;
    }
    this.file.set(selected);
  }

  protected run(commit: boolean): void {
    const file = this.file();
    if (!file) return;
    if (commit) {
      if (!this.reason.value.trim()) {
        this.error.set('Give a reason for the import.');
        return;
      }
      if (!confirm(`Import ${this.result()?.changeCount ?? 0} price change(s)?`)) return;
    }
    this.busy.set(true);
    this.error.set(null);
    this.service.importPrices(this.priceListId(), file, commit, commit ? this.reason.value.trim() : null).subscribe({
      next: (r) => {
        this.busy.set(false);
        this.result.set(r);
      },
      error: (e) => {
        this.busy.set(false);
        this.error.set(problemDetail(e));
      },
    });
  }

  protected template(format: 'csv' | 'xlsx'): void {
    this.download(this.service.template(format));
  }

  protected exportPrices(format: 'csv' | 'xlsx'): void {
    this.download(this.service.exportPrices(this.priceListId(), format, this.includeUnpriced()));
  }

  private download(request: Observable<DownloadedFile>): void {
    this.busy.set(true);
    request.subscribe({
      next: (f) => {
        this.busy.set(false);
        saveFile(f);
      },
      error: (e) => {
        this.busy.set(false);
        this.error.set(problemDetail(e));
      },
    });
  }
}
