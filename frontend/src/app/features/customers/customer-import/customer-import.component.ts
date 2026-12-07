import { HttpErrorResponse } from '@angular/common/http';
import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { CustomerImportResult, CustomerPermissions, DuplicateHandling, TabularFormat } from '../customer.models';
import { CustomerService, DownloadedFile, saveFile } from '../customer.service';
import { Observable } from 'rxjs';

const MAX_FILE_BYTES = 5 * 1024 * 1024;

/**
 * Two-step import: the file is validated first and every problem is listed by row and column; it is imported
 * only when the user commits and no row has errors (all or nothing). Export uses the list filters.
 */
@Component({
  selector: 'app-customer-import',
  imports: [RouterLink],
  templateUrl: './customer-import.component.html',
})
export class CustomerImportComponent {
  private readonly customers = inject(CustomerService);
  private readonly auth = inject(AuthenticationService);

  protected readonly canImport = computed(() => this.auth.hasPermission(CustomerPermissions.import));
  protected readonly canExport = computed(() => this.auth.hasPermission(CustomerPermissions.export));

  protected readonly file = signal<File | null>(null);
  protected readonly duplicateHandling = signal<DuplicateHandling>('skip');
  protected readonly result = signal<CustomerImportResult | null>(null);
  protected readonly busy = signal<'validate' | 'commit' | 'download' | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly exportFormat = signal<TabularFormat>('xlsx');
  protected readonly exportScope = signal<'shop' | 'all'>('shop');
  protected readonly exportInactive = signal(false);

  protected readonly canCommit = computed(() => {
    const r = this.result();
    return !!r && !r.committed && r.errors.length === 0 && r.validRows > 0 && !this.busy();
  });

  protected onFile(event: Event): void {
    const selected = (event.target as HTMLInputElement).files?.[0] ?? null;
    this.result.set(null);
    this.error.set(null);
    if (selected && !/\.(csv|xlsx)$/i.test(selected.name)) {
      this.error.set('Choose a .csv or .xlsx file.');
      this.file.set(null);
      return;
    }
    if (selected && selected.size > MAX_FILE_BYTES) {
      this.error.set('The file is larger than 5 MB.');
      this.file.set(null);
      return;
    }
    this.file.set(selected);
  }

  protected setHandling(value: DuplicateHandling): void {
    this.duplicateHandling.set(value);
    // The preview depends on the choice, so validate again before allowing commit.
    if (this.result() && !this.result()!.committed) this.run(false);
  }

  protected run(commit: boolean): void {
    const file = this.file();
    if (!file) return;
    if (commit && !confirm(`Import ${this.importableCount()} customer(s)? This cannot be undone automatically.`)) return;
    this.busy.set(commit ? 'commit' : 'validate');
    this.error.set(null);
    this.customers.importCustomers(file, commit, this.duplicateHandling()).subscribe({
      next: (result) => {
        this.result.set(result);
        this.busy.set(null);
      },
      error: (error) => {
        this.busy.set(null);
        this.error.set(problemText(error));
      },
    });
  }

  protected importableCount(): number {
    const r = this.result();
    if (!r) return 0;
    return this.duplicateHandling() === 'skip' ? r.validRows - r.duplicates.length : r.validRows;
  }

  protected downloadTemplate(format: TabularFormat): void {
    this.download(this.customers.downloadTemplate(format));
  }

  protected exportCustomers(): void {
    this.download(this.customers.exportCustomers(this.exportFormat(), { scope: this.exportScope(), isActive: this.exportInactive() ? null : true, sortBy: 'code' }));
  }

  private download(request: Observable<DownloadedFile>): void {
    this.busy.set('download');
    this.error.set(null);
    request.subscribe({
      next: (file) => {
        saveFile(file);
        this.busy.set(null);
      },
      error: (error) => {
        this.busy.set(null);
        this.error.set(problemText(error));
      },
    });
  }
}

function problemText(error: unknown): string {
  if (!(error instanceof HttpErrorResponse)) return 'Something went wrong.';
  if (error.status === 0) return 'The server could not be reached.';
  if (error.status === 403) return 'You do not have permission to do this.';
  const body = error.error as { detail?: string; errors?: Record<string, string[]> } | null;
  const first = body?.errors ? Object.values(body.errors)[0]?.[0] : null;
  return first ?? body?.detail ?? 'The request could not be completed.';
}
