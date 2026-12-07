import { Component, inject, input, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { problemDetail } from '../../../shared/validation/form-validators';
import { PriceList, todayIso } from '../../pricing/pricing.models';
import { PriceListService } from '../../pricing/price-list.service';
import { CustomerPricingService } from '../customer-pricing.service';
import { dateProblem, PriceListAssignments } from '../customer-pricing.models';

/** Which price list the customer buys from in this shop; without one, the shop default applies. */
@Component({
  selector: 'app-customer-price-list-assignment',
  imports: [ReactiveFormsModule],
  template: `
    <section class="ui-card">
      <h2>Price list</h2>
      @if (data(); as d) {
        <p>
          @if (d.currentAssignment; as c) {
            Buys from <strong>{{ c.priceListName }}</strong> ({{ c.currencyCode }}) since {{ c.effectiveFrom }}{{ c.effectiveTo ? ' until ' + c.effectiveTo : '' }}.
          } @else {
            No assigned list: the shop's default price list applies.
          }
        </p>
        @if (message(); as m) { <p class="ui-alert" [class.ui-alert-success]="!m.error" role="status">{{ m.text }}</p> }
        @if (canAssign()) {
          <form [formGroup]="form" (ngSubmit)="assign()" class="ui-form-grid" novalidate>
            <label class="ui-field">Price list
              <select formControlName="priceListId">
                <option value="" disabled>Select a price list</option>
                @for (l of lists(); track l.priceListId) { <option [value]="l.priceListId">{{ l.priceListName }} ({{ l.currencyCode }}){{ l.isDefault ? ' · default' : '' }}</option> }
              </select></label>
            <label class="ui-field">From <input type="date" formControlName="effectiveFrom" [min]="today" /></label>
            <label class="ui-field">Until <input type="date" formControlName="effectiveTo" /><small>Optional.</small></label>
            <label class="ui-field">Reason <input formControlName="reason" maxlength="500" /></label>
            @if (problem(); as p) { <p class="ui-error ui-span-all">{{ p }}</p> }
            <div class="ui-actions ui-span-all">
              <button class="ui-btn" type="submit" [disabled]="busy()">{{ d.currentAssignment ? 'Change price list' : 'Assign price list' }}</button>
              @if (d.currentAssignment) { <button class="ui-btn ui-btn-secondary" type="button" [disabled]="busy()" (click)="remove()">Remove assignment</button> }
            </div>
          </form>
        }
        @if (d.assignments.length) {
          <table class="ui-table" style="margin-top: 12px">
            <thead><tr><th>Price list</th><th>From</th><th>Until</th><th>Status</th></tr></thead>
            <tbody>
              @for (a of d.assignments; track a.customerPriceListAssignmentId) {
                <tr>
                  <td>{{ a.priceListName }}</td><td>{{ a.effectiveFrom }}</td><td>{{ a.effectiveTo ?? 'open' }}</td>
                  <td>@if (a.isCurrent) { <span class="ui-badge">Current</span> } @else if (!a.isActive) { <span class="ui-badge ui-badge-muted">Cancelled</span> } @else if (a.effectiveFrom > today) { <span class="ui-badge ui-badge-gold">Scheduled</span> } @else { <span class="ui-badge ui-badge-muted">Ended</span> }</td>
                </tr>
              }
            </tbody>
          </table>
        }
      } @else if (failed()) {
        <p class="ui-alert" role="alert">The price list assignment could not be loaded.</p>
      } @else {
        <p class="ui-muted">Loading…</p>
      }
    </section>
  `,
})
export class CustomerPriceListAssignmentComponent implements OnInit {
  readonly customerId = input.required<string>();
  readonly canAssign = input(false);

  private readonly service = inject(CustomerPricingService);
  private readonly priceLists = inject(PriceListService);
  protected readonly today = todayIso();
  protected readonly data = signal<PriceListAssignments | null>(null);
  protected readonly lists = signal<PriceList[]>([]);
  protected readonly failed = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal<{ text: string; error: boolean } | null>(null);

  protected readonly form = inject(FormBuilder).nonNullable.group({
    priceListId: ['', Validators.required],
    effectiveFrom: [todayIso()],
    effectiveTo: [''],
    reason: ['', Validators.maxLength(500)],
  });

  ngOnInit(): void {
    this.load();
    this.priceLists.list({ isActive: true }).subscribe({ next: (l) => this.lists.set(l) });
  }

  protected problem(): string | null {
    const v = this.form.getRawValue();
    return dateProblem(v.effectiveFrom, v.effectiveTo, this.today);
  }

  protected assign(): void {
    if (this.form.invalid || this.problem()) {
      this.form.markAllAsTouched();
      return;
    }
    const v = this.form.getRawValue();
    this.run(this.service.assign(this.customerId(), v.priceListId, v.effectiveFrom || null, v.effectiveTo || null, v.reason.trim() || null), 'Price list assigned.');
  }

  protected remove(): void {
    const reason = prompt('Remove the assigned price list from today? Give a reason:')?.trim();
    if (!reason) return;
    this.run(this.service.removeAssignment(this.customerId(), reason, null), 'Assignment removed; the shop default list applies.');
  }

  private load(): void {
    this.service.assignments(this.customerId()).subscribe({ next: (d) => this.data.set(d), error: () => this.failed.set(true) });
  }

  private run(request: ReturnType<CustomerPricingService['assignments']>, done: string): void {
    this.busy.set(true);
    this.message.set(null);
    request.subscribe({
      next: (d) => {
        this.busy.set(false);
        this.data.set(d);
        this.message.set({ text: done, error: false });
      },
      error: (e) => {
        this.busy.set(false);
        this.message.set({ text: problemDetail(e), error: true });
      },
    });
  }
}
