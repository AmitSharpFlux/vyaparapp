import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { concatMap, from, last, Observable, of, switchMap } from 'rxjs';
import { apiErrorMessage, InvoiceListItem } from '../../billing/billing.models';
import { InvoiceService } from '../../billing/invoice.service';
import { todayIso } from '../../payments/payment-validators';
import {
  estimateLineValue,
  quantityErrors,
  RETURN_REASONS,
  ReturnableInvoice,
  ReturnableLine,
  roundMoney,
  SalesReturn,
  STOCK_CONDITIONS,
  StockCondition,
} from '../returns.models';
import { ReturnsService } from '../returns.service';

interface LineEntry {
  quantity: number;
  condition: StockCondition;
  remarks: string;
}

/**
 * Creates a return against an issued invoice (or edits a draft). Only quantities still returnable on each invoice line
 * can be entered; the API recomputes amounts from the invoice snapshots and re-checks every limit.
 */
@Component({
  selector: 'app-return-form',
  imports: [DatePipe, DecimalPipe, FormsModule, RouterLink],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">Sales returns</p>
        <h1>{{ editingId ? 'Edit return' : 'New return' }}</h1>
        <p>Select the invoice, the quantities coming back and why. The return goes to an approver before anything is refunded or credited.</p>
      </div>
      <div class="ui-actions"><a class="ui-btn ui-btn-secondary" [routerLink]="editingId ? ['/returns', editingId] : ['/returns']">Back</a></div>
    </header>

    @if (!invoice() && !editingId) {
      <section class="ui-card">
        <h2>Find the invoice</h2>
        <form class="ui-toolbar" (ngSubmit)="searchInvoices()">
          <label class="ui-field">Invoice number or customer<input name="term" [(ngModel)]="term" placeholder="INV-1000-26 or customer" /></label>
          <div class="ui-actions"><button class="ui-btn ui-btn-secondary" type="submit">Search</button></div>
        </form>
        @if (matches().length) {
          <table class="ui-table ui-table-stack">
            <thead><tr><th>Invoice</th><th>Customer</th><th>Date</th><th class="ui-num">Total</th><th></th></tr></thead>
            <tbody>
              @for (match of matches(); track match.invoiceId) {
                <tr>
                  <td>{{ match.invoiceNumber }}</td>
                  <td data-label="Customer">{{ match.customerName }}</td>
                  <td data-label="Date">{{ match.invoiceDate | date: 'mediumDate' }}</td>
                  <td data-label="Total" class="ui-num">{{ match.grandTotal | number: '1.2-2' }}</td>
                  <td><button class="ui-btn ui-btn-secondary" type="button" (click)="selectInvoice(match.invoiceId)">Select</button></td>
                </tr>
              }
            </tbody>
          </table>
        } @else if (searched()) {
          <p class="ui-muted">No issued invoice matches.</p>
        }
      </section>
    }

    @if (error()) { <p class="ui-alert" role="alert">{{ error() }}</p> }

    @if (invoice(); as source) {
      <section class="ui-card">
        <dl class="ui-figures" aria-label="Original invoice">
          <div><dt>Invoice</dt><dd><a [routerLink]="['/invoices', source.invoiceId]">{{ source.invoiceNumber }}</a></dd></div>
          <div><dt>Date</dt><dd>{{ source.invoiceDate | date: 'mediumDate' }}</dd></div>
          <div><dt>Customer</dt><dd>{{ source.customerName }}</dd></div>
          <div><dt>Invoice total</dt><dd>₹{{ source.grandTotal | number: '1.2-2' }}</dd></div>
          <div><dt>Paid</dt><dd>₹{{ source.amountPaid | number: '1.2-2' }}</dd></div>
        </dl>
        @if (source.invoiceStatus !== 'issued') {
          <p class="ui-alert" role="alert">This invoice is cancelled; nothing can be returned against it.</p>
        }

        <table class="ui-table ui-table-stack">
          <thead>
            <tr><th>Item</th><th class="ui-num">Invoiced</th><th class="ui-num">Already returned</th><th class="ui-num">Returnable</th><th>Return qty</th><th>Condition</th><th class="ui-num">Est. value</th></tr>
          </thead>
          <tbody>
            @for (line of lines(); track line.invoiceItemId) {
              <tr>
                <td>{{ line.productName }} <div class="ui-muted">{{ line.skuCode }} · {{ line.unitPrice | number: '1.2-2' }}/{{ line.unitName }} · GST {{ line.gstRate }}%</div></td>
                <td data-label="Invoiced" class="ui-num">{{ line.invoicedQuantity }}</td>
                <td data-label="Already returned" class="ui-num">{{ line.returnedQuantity }}</td>
                <td data-label="Returnable" class="ui-num">{{ line.returnableQuantity }}</td>
                <td data-label="Return qty">
                  <input type="number" min="0" step="any" [max]="line.returnableQuantity" [attr.aria-label]="'Return quantity for ' + line.productName"
                    [disabled]="line.returnableQuantity <= 0" [ngModel]="entry(line).quantity" (ngModelChange)="setQuantity(line, $event)"
                    [class.ui-invalid]="errors()[line.invoiceItemId]" />
                  @if (errors()[line.invoiceItemId]; as message) { <div class="ui-error">{{ message }}</div> }
                </td>
                <td data-label="Condition">
                  <select [attr.aria-label]="'Condition of ' + line.productName" [ngModel]="entry(line).condition" (ngModelChange)="setCondition(line, $event)">
                    @for (condition of conditions; track condition.value) { <option [value]="condition.value">{{ condition.label }}</option> }
                  </select>
                </td>
                <td data-label="Est. value" class="ui-num">{{ estimate(line) | number: '1.2-2' }}</td>
              </tr>
            }
          </tbody>
        </table>
        <p class="ui-muted">Estimated return value ₹{{ total() | number: '1.2-2' }}. Invoice-level charges and round-off are not returned.</p>

        <div class="ui-form-grid">
          <label class="ui-field">Reason
            <select name="reason" [(ngModel)]="reasonCode">
              @for (reason of reasons; track reason.value) { <option [value]="reason.value">{{ reason.label }}</option> }
            </select>
          </label>
          <label class="ui-field">Return date<input type="date" name="returnDate" [(ngModel)]="returnDate" [max]="today" [min]="source.invoiceDate" /></label>
          <label class="ui-field ui-span-all">Remarks<textarea name="remarks" rows="2" maxlength="2000" [(ngModel)]="remarks"></textarea></label>
          @if (!editingId) {
            <label class="ui-field ui-span-all">Photos or documents (PNG, JPEG, WebP or PDF, up to 5 MB each)
              <input type="file" accept="image/png,image/jpeg,image/webp,application/pdf" multiple (change)="pickFiles($event)" />
            </label>
            @if (fileError()) { <p class="ui-error ui-span-all">{{ fileError() }}</p> }
          }
        </div>

        <div class="ui-actions">
          @if (editingId) {
            <button class="ui-btn" type="button" [disabled]="!canSave()" (click)="save(false)">Save changes</button>
          } @else {
            <button class="ui-btn ui-btn-secondary" type="button" [disabled]="!canSave()" (click)="save(false)">Save draft</button>
            <button class="ui-btn" type="button" [disabled]="!canSave()" (click)="save(true)">Submit for approval</button>
          }
        </div>
      </section>
    }
  `,
})
export class ReturnFormComponent implements OnInit {
  private readonly service = inject(ReturnsService);
  private readonly invoices = inject(InvoiceService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly reasons = RETURN_REASONS;
  protected readonly conditions = STOCK_CONDITIONS;
  protected readonly today = todayIso();
  protected readonly editingId = this.route.snapshot.paramMap.get('salesReturnId');

  protected term = '';
  protected reasonCode = 'damaged';
  protected returnDate = this.today;
  protected remarks = '';
  protected readonly matches = signal<InvoiceListItem[]>([]);
  protected readonly searched = signal(false);
  protected readonly invoice = signal<ReturnableInvoice | null>(null);
  protected readonly entries = signal<Record<string, LineEntry>>({});
  protected readonly files = signal<File[]>([]);
  protected readonly fileError = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly lines = computed(() => this.invoice()?.lines ?? []);
  protected readonly errors = computed(() =>
    quantityErrors(this.lines(), Object.fromEntries(Object.entries(this.entries()).map(([id, entry]) => [id, entry.quantity]))),
  );
  protected readonly selected = computed(() => this.lines().filter((line) => (this.entries()[line.invoiceItemId]?.quantity ?? 0) > 0));
  protected readonly total = computed(() =>
    roundMoney(this.selected().reduce((sum, line) => sum + estimateLineValue(line, this.entries()[line.invoiceItemId].quantity), 0)),
  );
  protected readonly canSave = computed(
    () => !this.busy() && this.selected().length > 0 && Object.keys(this.errors()).length === 0 && this.invoice()?.invoiceStatus === 'issued',
  );

  ngOnInit(): void {
    if (this.editingId) {
      this.service.get(this.editingId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
        next: (existing) => this.loadDraft(existing),
        error: (error: unknown) => this.error.set(apiErrorMessage(error, 'The return could not be loaded.')),
      });
      return;
    }
    const invoiceId = this.route.snapshot.queryParamMap.get('invoiceId');
    if (invoiceId) this.selectInvoice(invoiceId);
  }

  protected searchInvoices(): void {
    const term = this.term.trim();
    if (!term) return;
    const byNumber = /\d/.test(term);
    this.invoices
      .search({ invoiceNumber: byNumber ? term : undefined, customer: byNumber ? undefined : term, page: 1, pageSize: 20 })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (page) => {
          this.matches.set(page.items.filter((x) => x.status === 'issued'));
          this.searched.set(true);
        },
        error: (error: unknown) => this.error.set(apiErrorMessage(error, 'Invoices could not be searched.')),
      });
  }

  protected selectInvoice(invoiceId: string): void {
    this.error.set(null);
    this.service.returnable(invoiceId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (invoice) => {
        this.invoice.set(invoice);
        this.entries.set(Object.fromEntries(invoice.lines.map((line) => [line.invoiceItemId, { quantity: 0, condition: 'good' as StockCondition, remarks: '' }])));
      },
      error: (error: unknown) => this.error.set(apiErrorMessage(error, 'The invoice could not be loaded.')),
    });
  }

  protected entry(line: ReturnableLine): LineEntry {
    return this.entries()[line.invoiceItemId] ?? { quantity: 0, condition: 'good', remarks: '' };
  }

  protected setQuantity(line: ReturnableLine, value: number | string | null): void {
    const quantity = Number(value) || 0;
    this.entries.update((all) => ({ ...all, [line.invoiceItemId]: { ...this.entry(line), quantity } }));
  }

  protected setCondition(line: ReturnableLine, condition: StockCondition): void {
    this.entries.update((all) => ({ ...all, [line.invoiceItemId]: { ...this.entry(line), condition } }));
  }

  protected estimate(line: ReturnableLine): number {
    return estimateLineValue(line, this.entry(line).quantity);
  }

  protected pickFiles(event: Event): void {
    const input = event.target as HTMLInputElement;
    const picked = Array.from(input.files ?? []);
    const allowed = ['image/png', 'image/jpeg', 'image/webp', 'application/pdf'];
    const invalid = picked.find((file) => !allowed.includes(file.type) || file.size > 5 * 1024 * 1024);
    this.fileError.set(invalid ? `${invalid.name} is not a PNG, JPEG, WebP or PDF file up to 5 MB.` : picked.length > 10 ? 'Attach at most 10 files.' : null);
    this.files.set(this.fileError() ? [] : picked);
  }

  protected save(submit: boolean): void {
    const invoice = this.invoice();
    if (!invoice || !this.canSave()) return;
    this.busy.set(true);
    this.error.set(null);
    const items = this.selected().map((line) => ({
      invoiceItemId: line.invoiceItemId,
      quantity: this.entries()[line.invoiceItemId].quantity,
      condition: this.entries()[line.invoiceItemId].condition,
    }));
    const common = { returnDate: this.returnDate || null, reasonCode: this.reasonCode, remarks: this.remarks.trim() || null, items };
    const request: Observable<SalesReturn> = this.editingId
      ? this.service.update(this.editingId, common)
      : this.service.create({ ...common, invoiceId: invoice.invoiceId, submit }).pipe(
          switchMap((created) =>
            this.files().length === 0
              ? of(created)
              : from(this.files()).pipe(
                  concatMap((file) => this.service.uploadAttachment(created.salesReturnId, file)),
                  last(),
                ),
          ),
        );
    request.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (saved) => {
        this.busy.set(false);
        void this.router.navigate(['/returns', saved.salesReturnId]);
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.error.set(apiErrorMessage(error, 'The return could not be saved.'));
      },
    });
  }

  private loadDraft(existing: SalesReturn): void {
    this.reasonCode = existing.reasonCode;
    this.returnDate = existing.returnDate;
    this.remarks = existing.remarks ?? '';
    this.service.returnable(existing.invoiceId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (invoice) => {
        // The draft's own quantities are counted as returned by the API; they are available again while editing it.
        const own = new Map(existing.items.map((item) => [item.invoiceItemId, item]));
        this.invoice.set({
          ...invoice,
          lines: invoice.lines.map((line) => {
            const mine = own.get(line.invoiceItemId)?.quantity ?? 0;
            return { ...line, returnedQuantity: line.returnedQuantity - mine, returnableQuantity: line.returnableQuantity + mine };
          }),
        });
        this.entries.set(
          Object.fromEntries(
            invoice.lines.map((line) => {
              const mine = own.get(line.invoiceItemId);
              return [line.invoiceItemId, { quantity: mine?.quantity ?? 0, condition: mine?.reportedCondition ?? 'good', remarks: mine?.remarks ?? '' }];
            }),
          ),
        );
      },
      error: (error: unknown) => this.error.set(apiErrorMessage(error, 'The invoice could not be loaded.')),
    });
  }
}
