import { DatePipe } from '@angular/common';
import { Component, inject, input, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { PagedResult } from '../../products/product.models';
import { formatMoney } from '../../pricing/pricing.models';
import { CustomerPricingHistoryEntry } from '../customer-pricing.models';
import { CustomerPricingService } from '../customer-pricing.service';

const KIND_LABELS: Record<string, string> = {
  customer_sku_price: 'Special price',
  customer_type_price: 'Customer type rule',
  price_list_assignment: 'Price list assignment',
};

/** Append-only history of a customer's (or customer type's) pricing rules: what changed, from what, by whom and why. */
@Component({
  selector: 'app-customer-pricing-history',
  imports: [RouterLink, DatePipe],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">Pricing</p>
        <h1>Customer pricing history</h1>
        <p>Every change to special prices, customer type rules and price list assignments. History cannot be edited.</p>
      </div>
      <a class="ui-btn ui-btn-secondary" [routerLink]="customerId() ? ['/customer-pricing', customerId()] : ['/customer-pricing']">Back</a>
    </header>
    <section class="ui-card">
      @if (!customerId() && !customerTypeId()) {
        <div class="ui-empty"><strong>Open history from a customer or a customer type.</strong></div>
      } @else if (failed()) {
        <p class="ui-alert" role="alert">History could not be loaded.</p>
      } @else if (history(); as h) {
        @if (h.items.length) {
          <table class="ui-table ui-table-stack">
            <thead><tr><th>When</th><th>What</th><th>Change</th><th>Old → new</th><th>By</th><th>Reason</th></tr></thead>
            <tbody>
              @for (e of h.items; track e.customerPricingHistoryId) {
                <tr>
                  <td>{{ e.changedAt | date: 'medium' }}</td>
                  <td data-label="What">{{ kind(e.ruleKind) }}{{ e.skuCode ? ' · ' + e.skuCode : '' }}</td>
                  <td data-label="Change"><span class="ui-badge">{{ e.action }}</span></td>
                  <td data-label="Old → new">{{ e.previousPrice !== null || e.newPrice !== null ? money(e.previousPrice) + ' → ' + money(e.newPrice) : '—' }}</td>
                  <td data-label="By">{{ e.changedByName ?? '—' }}</td>
                  <td data-label="Reason">{{ e.reason }}</td>
                </tr>
              }
            </tbody>
          </table>
          <div class="ui-pager">
            <span>{{ h.totalCount }} change(s)</span>
            <div class="ui-actions">
              <button class="ui-btn ui-btn-secondary" type="button" [disabled]="h.page <= 1" (click)="go(h.page - 1)">Previous</button>
              <button class="ui-btn ui-btn-secondary" type="button" [disabled]="h.page >= h.totalPages" (click)="go(h.page + 1)">Next</button>
            </div>
          </div>
        } @else {
          <div class="ui-empty"><strong>No pricing changes yet.</strong></div>
        }
      } @else {
        <p class="ui-muted" aria-live="polite">Loading history…</p>
      }
    </section>
  `,
})
export class CustomerPricingHistoryComponent implements OnInit {
  /** Query parameters. */
  readonly customerId = input<string>();
  readonly customerTypeId = input<string>();

  private readonly service = inject(CustomerPricingService);
  protected readonly history = signal<PagedResult<CustomerPricingHistoryEntry> | null>(null);
  protected readonly failed = signal(false);

  ngOnInit(): void {
    this.go(1);
  }

  protected kind(value: string): string {
    return KIND_LABELS[value] ?? value;
  }

  protected money(value: number | null): string {
    return value === null ? '—' : formatMoney(value, 'INR');
  }

  protected go(page: number): void {
    if (!this.customerId() && !this.customerTypeId()) return;
    this.service.history({ customerId: this.customerId(), customerTypeId: this.customerTypeId(), page }).subscribe({
      next: (h) => this.history.set(h),
      error: () => this.failed.set(true),
    });
  }
}
