import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { DomSanitizer, SafeResourceUrl } from '@angular/platform-browser';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { InvoiceService } from '../invoice.service';
import { saveBlob } from '../pdf-download';

/**
 * Shows the stored invoice PDF. The file is fetched with the user's token and displayed from a blob URL that is
 * created by this component (never from user input) and revoked when the page closes.
 */
@Component({
  selector: 'app-invoice-pdf-preview',
  imports: [RouterLink],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">Billing</p>
        <h1>Invoice PDF</h1>
        <p>The printable copy, generated from the invoice as issued.</p>
      </div>
      <div class="ui-actions">
        <a class="ui-btn ui-btn-secondary" [routerLink]="['/invoices', invoiceId]">Back to invoice</a>
        <button class="ui-btn" type="button" [disabled]="!blob()" (click)="download()">Download</button>
      </div>
    </header>
    @if (error()) {
      <p class="ui-alert" role="alert">The PDF could not be generated. <button class="ui-btn ui-btn-secondary" type="button" (click)="load()">Retry</button></p>
    } @else if (url(); as source) {
      <iframe class="pdf-frame" [src]="source" title="Invoice PDF preview"></iframe>
    } @else {
      <p class="ui-muted" aria-live="polite">Preparing PDF…</p>
    }
  `,
  styles: `
    .pdf-frame {
      width: 100%;
      height: calc(100vh - 220px);
      min-height: 520px;
      border: 1px solid #e3e8e3;
      border-radius: 12px;
      background: #fff;
    }
  `,
})
export class InvoicePdfPreviewComponent {
  private readonly service = inject(InvoiceService);
  private readonly sanitizer = inject(DomSanitizer);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly invoiceId = inject(ActivatedRoute).snapshot.paramMap.get('invoiceId') ?? '';
  protected readonly url = signal<SafeResourceUrl | null>(null);
  protected readonly blob = signal<Blob | null>(null);
  protected readonly error = signal(false);
  private objectUrl: string | null = null;

  constructor() {
    this.destroyRef.onDestroy(() => this.revoke());
    this.load();
  }

  protected load(): void {
    this.error.set(false);
    this.service.pdf(this.invoiceId, true).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (blob) => {
        this.revoke();
        const pdf = blob.type === 'application/pdf' ? blob : new Blob([blob], { type: 'application/pdf' });
        this.objectUrl = URL.createObjectURL(pdf);
        this.blob.set(pdf);
        this.url.set(this.sanitizer.bypassSecurityTrustResourceUrl(this.objectUrl));
      },
      error: () => this.error.set(true),
    });
  }

  protected download(): void {
    const blob = this.blob();
    if (blob) saveBlob(blob, `Invoice-${this.invoiceId}.pdf`);
  }

  private revoke(): void {
    if (this.objectUrl) URL.revokeObjectURL(this.objectUrl);
    this.objectUrl = null;
  }
}
