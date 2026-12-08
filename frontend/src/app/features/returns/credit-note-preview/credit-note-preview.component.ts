import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { DomSanitizer, SafeResourceUrl } from '@angular/platform-browser';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { apiErrorMessage } from '../../billing/billing.models';
import { saveBlob } from '../../billing/pdf-download';
import { CreditNote } from '../returns.models';
import { ReturnsService } from '../returns.service';

/** Credit note details with the stored PDF, fetched with the user's token and shown from a revoked-on-close blob URL. */
@Component({
  selector: 'app-credit-note-preview',
  imports: [DatePipe, DecimalPipe, RouterLink],
  template: `
    @if (note(); as n) {
      <header class="ui-page-heading">
        <div>
          <p class="ui-eyebrow">Credit note</p>
          <h1>{{ n.creditNoteNumber }}</h1>
          <p>Against invoice <a [routerLink]="['/invoices', n.invoiceId]">{{ n.invoiceNumber }}</a> of {{ n.invoiceDate | date: 'mediumDate' }}
            for return <a [routerLink]="['/returns', n.salesReturnId]">{{ n.returnNumber }}</a></p>
        </div>
        <div class="ui-actions">
          <button class="ui-btn" type="button" [disabled]="!blob()" (click)="download(n)">Download PDF</button>
        </div>
      </header>
      <section class="ui-card">
        <dl class="ui-figures">
          <div><dt>Date</dt><dd>{{ n.creditNoteDate | date: 'mediumDate' }}</dd></div>
          <div><dt>Taxable</dt><dd>₹{{ n.taxableAmount | number: '1.2-2' }}</dd></div>
          <div><dt>CGST</dt><dd>₹{{ n.cgstAmount | number: '1.2-2' }}</dd></div>
          <div><dt>SGST</dt><dd>₹{{ n.sgstAmount | number: '1.2-2' }}</dd></div>
          <div><dt>IGST</dt><dd>₹{{ n.igstAmount | number: '1.2-2' }}</dd></div>
          <div class="ui-figure-due"><dt>Total credit</dt><dd>₹{{ n.totalAmount | number: '1.2-2' }}</dd></div>
        </dl>
        <p class="ui-muted">{{ n.reason }} · {{ n.gstTreatment === 'value_only' ? 'Value-only credit: GST not reduced' : 'GST reversed at the original invoice rates' }} · {{ n.amountInWords }}</p>
      </section>
    }
    @if (error()) {
      <p class="ui-alert" role="alert">{{ error() }}</p>
    } @else if (url(); as source) {
      <iframe class="pdf-frame" [src]="source" title="Credit note PDF preview"></iframe>
    } @else {
      <p class="ui-muted" aria-live="polite">Preparing PDF…</p>
    }
  `,
  styles: `
    .pdf-frame { width: 100%; height: calc(100vh - 320px); min-height: 520px; border: 1px solid #e3e8e3; border-radius: 12px; background: #fff; }
  `,
})
export class CreditNotePreviewComponent {
  private readonly service = inject(ReturnsService);
  private readonly sanitizer = inject(DomSanitizer);
  private readonly destroyRef = inject(DestroyRef);
  private readonly creditNoteId = inject(ActivatedRoute).snapshot.paramMap.get('creditNoteId') ?? '';

  protected readonly note = signal<CreditNote | null>(null);
  protected readonly url = signal<SafeResourceUrl | null>(null);
  protected readonly blob = signal<Blob | null>(null);
  protected readonly error = signal<string | null>(null);
  private objectUrl: string | null = null;

  constructor() {
    this.destroyRef.onDestroy(() => this.revoke());
    this.service.creditNote(this.creditNoteId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (note) => this.note.set(note),
      error: (error: unknown) => this.error.set(apiErrorMessage(error, 'The credit note could not be loaded.')),
    });
    this.service.creditNotePdf(this.creditNoteId, true).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (blob) => {
        this.revoke();
        const pdf = blob.type === 'application/pdf' ? blob : new Blob([blob], { type: 'application/pdf' });
        this.objectUrl = URL.createObjectURL(pdf);
        this.blob.set(pdf);
        this.url.set(this.sanitizer.bypassSecurityTrustResourceUrl(this.objectUrl));
      },
      error: () => this.error.set('The PDF could not be generated.'),
    });
  }

  protected download(note: CreditNote): void {
    const blob = this.blob();
    if (blob) saveBlob(blob, `CreditNote-${note.creditNoteNumber.replace(/[^A-Za-z0-9_-]/g, '-')}.pdf`);
  }

  private revoke(): void {
    if (this.objectUrl) URL.revokeObjectURL(this.objectUrl);
    this.objectUrl = null;
  }
}
