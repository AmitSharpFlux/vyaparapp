import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormArray, FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { catchError, debounceTime, distinctUntilChanged, map, of, startWith, switchMap } from 'rxjs';
import { CustomerListItem } from '../../customers/customer.models';
import { CustomerService } from '../../customers/customer.service';
import { apiErrorMessage, InvoiceListItem, PaymentMethod } from '../../billing/billing.models';
import { PaymentService } from '../payment.service';
import { moneyValidator, sumMoney, todayIso } from '../payment-validators';

interface SelectedCustomer {
  customerId: string;
  customerName: string;
  customerCode?: string;
}

/**
 * Records one receipt from a customer and splits it across their open invoices (oldest due first by default).
 * Any part not applied to an invoice is kept only if "keep the rest as an advance" is ticked; otherwise the API
 * refuses, so money is never silently over-applied or lost.
 */
@Component({
  selector: 'app-payment-entry',
  imports: [DatePipe, DecimalPipe, ReactiveFormsModule, RouterLink],
  templateUrl: './payment-entry.component.html',
})
export class PaymentEntryComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly payments = inject(PaymentService);
  private readonly customers = inject(CustomerService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly today = todayIso();
  protected readonly methods = toSignal(this.payments.methods().pipe(catchError(() => of([] as PaymentMethod[]))), {
    initialValue: [] as PaymentMethod[],
  });
  protected readonly customer = signal<SelectedCustomer | null>(null);
  protected readonly invoices = signal<InvoiceListItem[]>([]);
  protected readonly loadingInvoices = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly customerSearch = this.fb.control('');
  protected readonly customerResults = toSignal(
    this.customerSearch.valueChanges.pipe(
      debounceTime(250),
      map((text) => text.trim()),
      distinctUntilChanged(),
      switchMap((text) =>
        text.length < 2
          ? of([] as CustomerListItem[])
          : this.customers.search({ search: text, isActive: true, page: 1, pageSize: 8 }).pipe(
              map((page) => page.items),
              catchError(() => of([] as CustomerListItem[])),
            ),
      ),
    ),
    { initialValue: [] as CustomerListItem[] },
  );

  protected readonly form = this.fb.group({
    paymentMethodId: ['', Validators.required],
    amount: [0, [Validators.required, moneyValidator]],
    paymentDate: [this.today, Validators.required],
    referenceNumber: ['', Validators.maxLength(100)],
    notes: ['', Validators.maxLength(1000)],
    allowAdvance: [false],
    allocations: this.fb.array<ReturnType<PaymentEntryComponent['allocationControl']>>([]),
  });
  private readonly formValue = toSignal(this.form.valueChanges.pipe(startWith(this.form.getRawValue())));
  protected readonly selectedMethod = computed(() => {
    const id = this.formValue()?.paymentMethodId;
    return this.methods().find((x) => x.paymentMethodId === id) ?? null;
  });
  protected readonly totals = computed(() => {
    this.formValue();
    const amount = Number(this.form.controls.amount.value || 0);
    const allocated = sumMoney(this.allocations.getRawValue().map((x) => Number(x || 0)));
    return { amount, allocated, unallocated: sumMoney([amount, -allocated]) };
  });
  protected readonly totalOutstanding = computed(() => sumMoney(this.invoices().map((x) => x.outstandingAmount)));

  protected get allocations(): FormArray<ReturnType<PaymentEntryComponent['allocationControl']>> {
    return this.form.controls.allocations;
  }

  constructor() {
    const customerId = this.route.snapshot.queryParamMap.get('customerId');
    if (customerId) {
      this.customers.get(customerId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
        next: (customer) => this.chooseCustomer({ customerId: customer.customerId, customerName: customer.customerName, customerCode: customer.customerCode }),
        error: () => this.error.set('The customer could not be loaded.'),
      });
    }
  }

  protected chooseCustomer(customer: SelectedCustomer): void {
    this.customer.set(customer);
    this.customerSearch.setValue('', { emitEvent: false });
    this.loadingInvoices.set(true);
    this.payments
      .outstandingInvoices({ customerId: customer.customerId, page: 1, pageSize: 100 })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (page) => {
          this.loadingInvoices.set(false);
          this.invoices.set(page.items);
          this.allocations.clear();
          for (const invoice of page.items) this.allocations.push(this.allocationControl(invoice.outstandingAmount));
          const preselect = this.route.snapshot.queryParamMap.get('invoiceId');
          const index = page.items.findIndex((x) => x.invoiceId === preselect);
          if (index >= 0) {
            this.form.controls.amount.setValue(page.items[index].outstandingAmount);
            this.allocations.at(index).setValue(page.items[index].outstandingAmount);
          }
        },
        error: (error: unknown) => {
          this.loadingInvoices.set(false);
          this.invoices.set([]);
          this.error.set(apiErrorMessage(error, 'Open invoices could not be loaded.'));
        },
      });
  }

  protected changeCustomer(): void {
    this.customer.set(null);
    this.invoices.set([]);
    this.allocations.clear();
  }

  /** Applies the received amount to open invoices, oldest due date first. */
  protected autoAllocate(): void {
    let remaining = Math.round(Number(this.form.controls.amount.value || 0) * 100);
    this.invoices().forEach((invoice, index) => {
      const due = Math.round(invoice.outstandingAmount * 100);
      const applied = Math.min(due, Math.max(0, remaining));
      remaining -= applied;
      this.allocations.at(index).setValue(applied / 100);
    });
  }

  protected clearAllocations(): void {
    this.allocations.controls.forEach((control) => control.setValue(0));
  }

  protected submit(): void {
    const customer = this.customer();
    const method = this.selectedMethod();
    const value = this.form.getRawValue();
    if (method?.requiresReference && !value.referenceNumber.trim()) this.form.controls.referenceNumber.setErrors({ required: true });
    if (!customer) {
      this.error.set('Choose the customer who paid.');
      return;
    }
    if (this.form.invalid || this.busy()) {
      this.form.markAllAsTouched();
      return;
    }
    const totals = this.totals();
    if (totals.unallocated < 0) {
      this.error.set('The amounts applied to invoices add up to more than the payment.');
      return;
    }
    if (totals.unallocated > 0 && !value.allowAdvance) {
      this.error.set(`₹${totals.unallocated.toFixed(2)} is not applied to any invoice. Apply it, or tick "keep the rest as an advance".`);
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    this.payments
      .record({
        customerId: customer.customerId,
        paymentMethodId: value.paymentMethodId,
        amount: Number(value.amount),
        paymentDate: value.paymentDate,
        referenceNumber: value.referenceNumber.trim() || null,
        notes: value.notes.trim() || null,
        allowAdvance: value.allowAdvance,
        allocations: this.invoices()
          .map((invoice, index) => ({ invoiceId: invoice.invoiceId, amount: Number(value.allocations[index] || 0) }))
          .filter((x) => x.amount > 0),
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (payment) => this.router.navigate(['/payments', payment.paymentId]),
        error: (error: unknown) => {
          this.busy.set(false);
          this.error.set(apiErrorMessage(error, 'The payment could not be recorded.'));
        },
      });
  }

  private allocationControl(max: number) {
    return this.fb.control(0, [Validators.min(0), Validators.max(max), (control) => (Number(control.value) > 0 ? moneyValidator(control) : null)]);
  }
}
