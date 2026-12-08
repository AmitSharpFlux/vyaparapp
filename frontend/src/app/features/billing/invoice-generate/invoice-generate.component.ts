import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormArray, FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { startWith } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { moneyValidator, sumMoney, todayIso } from '../../payments/payment-validators';
import { apiErrorMessage, BillingPermissions, InvoiceableLine, InvoiceableOrder, paymentStatusLabel } from '../billing.models';
import { InvoiceService } from '../invoice.service';

interface FulfillmentGroup {
  fulfillmentId: string;
  fulfillmentNumber: number | null;
  fulfilledDate: string | null;
  lines: InvoiceableLine[];
  total: number;
}

/**
 * Issues an invoice from a confirmed order. Line amounts come from the order's locked prices and GST snapshots and
 * cannot be edited here; only post-tax adjustments (delivery charges, a discount with pricing authority, round-off)
 * and the printed details can be set.
 */
@Component({
  selector: 'app-invoice-generate',
  imports: [DatePipe, DecimalPipe, ReactiveFormsModule, RouterLink],
  templateUrl: './invoice-generate.component.html',
})
export class InvoiceGenerateComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly service = inject(InvoiceService);
  private readonly auth = inject(AuthenticationService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly statusLabel = paymentStatusLabel;
  protected readonly canDiscount = computed(() => this.auth.hasPermission(BillingPermissions.pricingOverride));
  protected readonly preview = signal<InvoiceableOrder | null>(null);
  protected readonly loading = signal(true);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly today = todayIso();
  protected readonly selected = signal<ReadonlySet<string>>(new Set());

  protected readonly form = this.fb.group({
    invoiceDate: [this.today, Validators.required],
    paymentTermsDays: [0, [Validators.required, Validators.min(0), Validators.max(365)]],
    paymentTerms: ['', Validators.maxLength(200)],
    notes: ['', Validators.maxLength(2000)],
    termsAndConditions: ['', Validators.maxLength(2000)],
    roundOff: [false],
    adjustments: this.fb.array<ReturnType<InvoiceGenerateComponent['adjustmentGroup']>>([]),
  });
  private readonly formValue = toSignal(this.form.valueChanges.pipe(startWith(this.form.getRawValue())));

  /** Bulk orders bill per fulfillment; each group can be included or left for a later invoice. */
  protected readonly groups = computed<FulfillmentGroup[]>(() => {
    const preview = this.preview();
    if (!preview?.isBulkOrder) return [];
    const groups = new Map<string, FulfillmentGroup>();
    for (const line of preview.lines) {
      const id = line.orderFulfillmentId ?? '';
      const group = groups.get(id) ?? { fulfillmentId: id, fulfillmentNumber: line.fulfillmentNumber, fulfilledDate: line.fulfilledDate, lines: [], total: 0 };
      group.lines.push(line);
      group.total = sumMoney([group.total, line.finalLineAmount]);
      groups.set(id, group);
    }
    return [...groups.values()];
  });

  protected readonly billedLines = computed(() => {
    const preview = this.preview();
    if (!preview) return [];
    if (!preview.isBulkOrder) return preview.lines;
    const selected = this.selected();
    return preview.lines.filter((line) => !!line.orderFulfillmentId && selected.has(line.orderFulfillmentId));
  });

  /** Estimate shown before issuing; the API computes the authoritative totals. */
  protected readonly estimate = computed(() => {
    this.formValue();
    const lines = this.billedLines();
    const linesTotal = sumMoney(lines.map((x) => x.finalLineAmount));
    const adjustments = this.adjustments.getRawValue().map((x) => (x.adjustmentType === 'discount' ? -1 : 1) * Number(x.amount || 0));
    const beforeRound = sumMoney([linesTotal, ...adjustments]);
    const roundOff = this.form.controls.roundOff.value ? sumMoney([Math.round(beforeRound), -beforeRound]) : 0;
    return {
      taxable: sumMoney(lines.map((x) => x.taxableAmount)),
      tax: sumMoney(lines.map((x) => x.taxAmount)),
      linesTotal,
      roundOff,
      total: sumMoney([beforeRound, roundOff]),
    };
  });

  protected get adjustments(): FormArray<ReturnType<InvoiceGenerateComponent['adjustmentGroup']>> {
    return this.form.controls.adjustments;
  }

  constructor() {
    this.load();
  }

  protected load(): void {
    const orderId = this.route.snapshot.paramMap.get('orderId');
    if (!orderId) {
      this.loading.set(false);
      this.error.set('Order ID is missing.');
      return;
    }
    this.loading.set(true);
    this.error.set(null);
    this.service.invoiceable(orderId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (preview) => {
        this.preview.set(preview);
        this.selected.set(new Set(preview.lines.map((x) => x.orderFulfillmentId).filter((x): x is string => !!x)));
        this.form.patchValue({
          paymentTermsDays: preview.defaultPaymentTermsDays,
          termsAndConditions: preview.defaultTermsAndConditions ?? '',
        });
        this.loading.set(false);
      },
      error: (error: unknown) => {
        this.loading.set(false);
        this.error.set(apiErrorMessage(error, 'The order could not be loaded for invoicing.'));
      },
    });
  }

  protected toggle(fulfillmentId: string, checked: boolean): void {
    const next = new Set(this.selected());
    if (checked) next.add(fulfillmentId);
    else next.delete(fulfillmentId);
    this.selected.set(next);
  }

  protected addAdjustment(type: 'charge' | 'discount'): void {
    if (this.adjustments.length >= 10) return;
    this.adjustments.push(this.adjustmentGroup(type));
  }

  protected removeAdjustment(index: number): void {
    this.adjustments.removeAt(index);
  }

  protected submit(): void {
    const preview = this.preview();
    if (!preview || this.busy()) return;
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    if (!this.billedLines().length) {
      this.error.set('Select at least one fulfillment to invoice.');
      return;
    }
    if (this.estimate().total < 0) {
      this.error.set('Discounts cannot exceed the invoice total.');
      return;
    }
    const value = this.form.getRawValue();
    const allSelected = this.groups().every((group) => this.selected().has(group.fulfillmentId));
    this.busy.set(true);
    this.error.set(null);
    this.service
      .generate(preview.orderId, preview.isBulkOrder, {
        invoiceDate: value.invoiceDate,
        paymentTermsDays: Number(value.paymentTermsDays),
        paymentTerms: value.paymentTerms.trim() || null,
        notes: value.notes.trim() || null,
        termsAndConditions: value.termsAndConditions.trim() || null,
        roundOff: value.roundOff,
        adjustments: value.adjustments.map((x) => ({ adjustmentType: x.adjustmentType, description: x.description.trim(), amount: Number(x.amount) })),
        fulfillmentIds: preview.isBulkOrder && !allSelected ? [...this.selected()] : null,
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (invoice) => this.router.navigate(['/invoices', invoice.invoiceId]),
        error: (error: unknown) => {
          this.busy.set(false);
          this.error.set(apiErrorMessage(error, 'The invoice could not be generated.'));
        },
      });
  }

  private adjustmentGroup(type: 'charge' | 'discount') {
    return this.fb.group({
      adjustmentType: [type as 'charge' | 'discount', Validators.required],
      description: [type === 'charge' ? 'Delivery charge' : 'Discount', [Validators.required, Validators.maxLength(200)]],
      amount: [0, [Validators.required, moneyValidator]],
    });
  }
}
