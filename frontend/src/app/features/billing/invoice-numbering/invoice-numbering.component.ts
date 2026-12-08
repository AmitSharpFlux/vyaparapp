import { DatePipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { startWith } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { apiErrorMessage, BillingPermissions, InvoiceNumbering, previewInvoiceNumber, SuffixMode } from '../billing.models';
import { InvoiceService } from '../invoice.service';

const MONTHS = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];

/**
 * Invoice number format and sequence. Numbers are drawn by the API inside the issuing transaction; this screen only
 * changes the format or moves the sequence forward, and every change needs a reason that is kept in the audit log.
 */
@Component({
  selector: 'app-invoice-numbering',
  imports: [DatePipe, ReactiveFormsModule, RouterLink],
  templateUrl: './invoice-numbering.component.html',
})
export class InvoiceNumberingComponent {
  private readonly service = inject(InvoiceService);
  private readonly auth = inject(AuthenticationService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly months = MONTHS;
  protected readonly canManage = computed(() => this.auth.hasPermission(BillingPermissions.numberingManage));
  protected readonly numbering = signal<InvoiceNumbering | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly notice = signal<string | null>(null);

  protected readonly form = this.fb.group({
    prefix: ['INV-', [Validators.maxLength(20), Validators.pattern(/^[A-Za-z0-9/_-]*$/)]],
    minimumDigits: [0, [Validators.required, Validators.min(0), Validators.max(10)]],
    suffixMode: ['fy_start_yy' as SuffixMode, Validators.required],
    customSuffix: ['', [Validators.maxLength(20), Validators.pattern(/^[A-Za-z0-9/_-]*$/)]],
    suffixSeparator: ['-'],
    financialYearStartMonth: [4, [Validators.required, Validators.min(1), Validators.max(12)]],
    resetEveryFinancialYear: [true],
    startingNumber: [1, [Validators.required, Validators.min(1), Validators.max(999_999_999_999)]],
    reason: ['', [Validators.required, Validators.maxLength(500)]],
  });
  protected readonly resetForm = this.fb.group({
    nextNumber: [1, [Validators.required, Validators.min(1), Validators.max(999_999_999_999)]],
    reason: ['', [Validators.required, Validators.maxLength(500)]],
  });

  private readonly formValue = toSignal(this.form.valueChanges.pipe(startWith(this.form.getRawValue())), { initialValue: this.form.getRawValue() });
  protected readonly preview = computed(() => {
    const value = { ...this.form.getRawValue(), ...this.formValue() };
    const next = this.numbering()?.nextNumber ?? value.startingNumber ?? 1;
    return previewInvoiceNumber(
      {
        prefix: value.prefix ?? '',
        minimumDigits: Number(value.minimumDigits ?? 0),
        suffixMode: (value.suffixMode ?? 'none') as SuffixMode,
        customSuffix: value.customSuffix ?? null,
        suffixSeparator: value.suffixSeparator ?? '',
        financialYearStartMonth: Number(value.financialYearStartMonth ?? 4),
      },
      new Date(),
      Math.max(1, Number(next)),
    );
  });
  protected readonly yearlyResetWithoutYear = computed(() => {
    const value = this.formValue();
    return !!value.resetEveryFinancialYear && (value.suffixMode === 'none' || value.suffixMode === 'custom');
  });

  constructor() {
    this.load();
  }

  protected load(): void {
    this.service.numbering().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (numbering) => this.apply(numbering),
      error: (error: unknown) => this.error.set(apiErrorMessage(error, 'Invoice numbering could not be loaded.')),
    });
  }

  protected save(): void {
    if (this.form.invalid || this.busy()) {
      this.form.markAllAsTouched();
      return;
    }
    const value = this.form.getRawValue();
    this.run(
      this.service.updateNumbering({
        ...value,
        prefix: value.prefix.trim().toUpperCase(),
        customSuffix: value.suffixMode === 'custom' ? value.customSuffix.trim().toUpperCase() || null : null,
        minimumDigits: Number(value.minimumDigits),
        financialYearStartMonth: Number(value.financialYearStartMonth),
        startingNumber: Number(value.startingNumber),
        reason: value.reason.trim(),
      }),
      'Numbering format saved. New invoices use it from now on.',
    );
  }

  protected reset(): void {
    if (this.resetForm.invalid || this.busy()) {
      this.resetForm.markAllAsTouched();
      return;
    }
    const value = this.resetForm.getRawValue();
    this.run(this.service.resetSequence(Number(value.nextNumber), value.reason.trim()), `The next invoice will be number ${value.nextNumber}.`);
  }

  protected actionLabel(action: string): string {
    return action === 'sequence_reset' ? 'Sequence moved' : action === 'settings_updated' ? 'Format changed' : action.replaceAll('_', ' ');
  }

  private run(request: ReturnType<InvoiceService['numbering']>, message: string): void {
    this.busy.set(true);
    this.error.set(null);
    this.notice.set(null);
    request.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (numbering) => {
        this.busy.set(false);
        this.apply(numbering);
        this.notice.set(message);
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.error.set(apiErrorMessage(error, 'The change could not be saved.'));
      },
    });
  }

  private apply(numbering: InvoiceNumbering): void {
    this.numbering.set(numbering);
    this.form.reset({
      prefix: numbering.prefix,
      minimumDigits: numbering.minimumDigits,
      suffixMode: numbering.suffixMode,
      customSuffix: numbering.customSuffix ?? '',
      suffixSeparator: numbering.suffixSeparator,
      financialYearStartMonth: numbering.financialYearStartMonth,
      resetEveryFinancialYear: numbering.resetEveryFinancialYear,
      startingNumber: numbering.startingNumber,
      reason: '',
    });
    this.resetForm.reset({ nextNumber: numbering.nextNumber, reason: '' });
    if (this.canManage()) {
      this.form.enable();
      this.resetForm.enable();
    } else {
      this.form.disable();
      this.resetForm.disable();
    }
  }
}
