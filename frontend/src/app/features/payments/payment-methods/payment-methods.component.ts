import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { apiErrorMessage, BillingPermissions, PaymentMethod } from '../../billing/billing.models';
import { PaymentService } from '../payment.service';

/**
 * Payment methods offered when recording payments. Cash, UPI, bank transfer, card and cheque are provided; shops
 * can add their own. Methods are deactivated rather than deleted, so past payments keep their method.
 */
@Component({
  selector: 'app-payment-methods',
  imports: [ReactiveFormsModule, RouterLink],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">Billing settings</p>
        <h1>Payment methods</h1>
        <p>How customers can pay. Methods that need a reference (UPI, cheque…) ask for it when a payment is recorded.</p>
      </div>
      <div class="ui-actions"><a class="ui-btn ui-btn-secondary" routerLink="/payments">Back to payments</a></div>
    </header>
    @if (error(); as message) { <p class="ui-alert" role="alert">{{ message }}</p> }
    @if (notice(); as message) { <p class="ui-alert ui-alert-success" role="status">{{ message }}</p> }

    <section class="ui-card">
      <table class="ui-table ui-table-stack">
        <thead><tr><th>Method</th><th>Code</th><th>Reference</th><th>Order</th><th>Status</th><th></th></tr></thead>
        <tbody>
          @for (method of methods(); track method.paymentMethodId) {
            <tr>
              <td>{{ method.methodName }} @if (method.isSystem) { <span class="ui-badge ui-badge-muted">Standard</span> }</td>
              <td data-label="Code">{{ method.methodCode }}</td>
              <td data-label="Reference">{{ method.requiresReference ? 'Required' : 'Optional' }}</td>
              <td data-label="Order">{{ method.sortOrder }}</td>
              <td data-label="Status"><span [class]="method.isActive ? 'ui-badge' : 'ui-badge ui-badge-muted'">{{ method.isActive ? 'Active' : 'Inactive' }}</span></td>
              <td>@if (canManage()) { <button class="ui-btn ui-btn-secondary" type="button" (click)="edit(method)">Edit</button> }</td>
            </tr>
          }
        </tbody>
      </table>
    </section>

    @if (canManage()) {
      <form class="ui-card" [formGroup]="form" (ngSubmit)="save()" novalidate>
        <h2>{{ editing() ? 'Edit ' + editing()!.methodName : 'Add a payment method' }}</h2>
        <div class="ui-form-grid">
          @if (!editing()) {
            <label class="ui-field" [class.ui-invalid]="form.controls.methodCode.invalid && form.controls.methodCode.touched">
              Code<input formControlName="methodCode" maxlength="30" placeholder="wallet" />
              <small>Lowercase letters, digits and underscores; cannot be changed later.</small>
            </label>
          }
          <label class="ui-field" [class.ui-invalid]="form.controls.methodName.invalid && form.controls.methodName.touched">Name<input formControlName="methodName" maxlength="60" /></label>
          <label class="ui-field">Sort order<input formControlName="sortOrder" type="number" min="0" max="1000" /></label>
          <label class="ui-check"><input type="checkbox" formControlName="requiresReference" /> Reference number required</label>
          @if (editing()) { <label class="ui-check"><input type="checkbox" formControlName="isActive" /> Active</label> }
        </div>
        <div class="ui-actions">
          <button class="ui-btn" type="submit" [disabled]="busy()">{{ editing() ? 'Save changes' : 'Add method' }}</button>
          @if (editing()) { <button class="ui-btn ui-btn-secondary" type="button" (click)="startNew()">Cancel</button> }
        </div>
      </form>
    }
  `,
})
export class PaymentMethodsComponent {
  private readonly service = inject(PaymentService);
  private readonly auth = inject(AuthenticationService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly canManage = computed(() => this.auth.hasPermission(BillingPermissions.paymentMethodsManage));
  protected readonly methods = signal<PaymentMethod[]>([]);
  protected readonly editing = signal<PaymentMethod | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly notice = signal<string | null>(null);
  protected readonly form = this.fb.group({
    methodCode: ['', [Validators.required, Validators.pattern(/^[a-z][a-z0-9_]{1,29}$/)]],
    methodName: ['', [Validators.required, Validators.maxLength(60)]],
    requiresReference: [false],
    isActive: [true],
    sortOrder: [100, [Validators.min(0), Validators.max(1000)]],
  });

  constructor() {
    this.load();
  }

  protected edit(method: PaymentMethod): void {
    this.editing.set(method);
    this.form.reset({ ...method });
    this.form.controls.methodCode.disable();
  }

  protected startNew(): void {
    this.editing.set(null);
    this.form.reset({ methodCode: '', methodName: '', requiresReference: false, isActive: true, sortOrder: 100 });
    this.form.controls.methodCode.enable();
  }

  protected save(): void {
    if (this.form.invalid || this.busy()) {
      this.form.markAllAsTouched();
      return;
    }
    const value = this.form.getRawValue();
    const editing = this.editing();
    const input = { methodName: value.methodName.trim(), requiresReference: value.requiresReference, sortOrder: Number(value.sortOrder) };
    const request = editing
      ? this.service.updateMethod(editing.paymentMethodId, { ...input, isActive: value.isActive })
      : this.service.createMethod({ ...input, methodCode: value.methodCode.trim() });
    this.busy.set(true);
    this.error.set(null);
    request.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.busy.set(false);
        this.notice.set(editing ? 'Payment method updated.' : 'Payment method added.');
        this.startNew();
        this.load();
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.error.set(apiErrorMessage(error, 'The payment method could not be saved.'));
      },
    });
  }

  private load(): void {
    this.service.methods(true).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (methods) => this.methods.set(methods),
      error: (error: unknown) => this.error.set(apiErrorMessage(error, 'Payment methods could not be loaded.')),
    });
  }
}
