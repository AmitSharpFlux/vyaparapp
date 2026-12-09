import { DecimalPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { apiErrorMessage } from '../../billing/billing.models';
import { formatQuantity, lineErrors, SkuChoice, StockInResult, today, Warehouse } from '../inventory.models';
import { InventoryService } from '../inventory.service';
import { InventoryNavComponent } from '../shared/inventory-nav.component';
import { SkuPickerComponent } from '../shared/sku-picker.component';

interface StockInLine {
  key: number;
  sku: SkuChoice | null;
  quantity: number | null;
  unitCost: number | null;
}

@Component({
  selector: 'app-stock-in',
  imports: [DecimalPipe, FormsModule, RouterLink, InventoryNavComponent, SkuPickerComponent],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">Inventory</p>
        <h1>Stock in</h1>
        <p>Record opening stock or goods received. The cost per unit is kept for stock valuation; selling prices are not affected.</p>
      </div>
    </header>
    <app-inventory-nav />

    <form class="ui-card" (ngSubmit)="save()">
      <div class="ui-form-grid">
        <label class="ui-field">Warehouse
          <select name="warehouseId" [(ngModel)]="warehouseId" required>
            @for (w of warehouses(); track w.warehouseId) { <option [value]="w.warehouseId">{{ w.warehouseName }}{{ w.isDefault ? ' (default)' : '' }}</option> }
          </select>
        </label>
        <label class="ui-field">Type
          <select name="transactionType" [(ngModel)]="transactionType">
            <option value="stock_in">Stock received</option>
            <option value="opening_stock">Opening stock</option>
          </select>
        </label>
        <label class="ui-field">Date<input type="date" name="transactionDate" [(ngModel)]="transactionDate" [max]="maxDate" /></label>
        <label class="ui-field">Bill / delivery note no.<input name="referenceNumber" [(ngModel)]="referenceNumber" maxlength="100" /></label>
      </div>

      <table class="ui-table">
        <thead><tr><th>SKU</th><th class="ui-num">Quantity</th><th class="ui-num">Cost per unit (₹)</th><th class="ui-num">Value (₹)</th><th></th></tr></thead>
        <tbody>
          @for (line of lines(); track line.key; let i = $index) {
            <tr>
              <td><app-sku-picker [label]="'SKU for line ' + (i + 1)" [selected]="line.sku" (picked)="update(i, { sku: $event })" /></td>
              <td class="ui-num"><input type="number" min="0" step="any" [name]="'qty' + line.key" [ngModel]="line.quantity"
                (ngModelChange)="update(i, { quantity: $event })" [attr.aria-label]="'Quantity for line ' + (i + 1)" /></td>
              <td class="ui-num"><input type="number" min="0" step="any" [name]="'cost' + line.key" [ngModel]="line.unitCost"
                (ngModelChange)="update(i, { unitCost: $event })" [attr.aria-label]="'Cost per unit for line ' + (i + 1)" /></td>
              <td class="ui-num">{{ (line.quantity ?? 0) * (line.unitCost ?? 0) | number: '1.2-2' }}</td>
              <td><button class="ui-btn ui-btn-secondary" type="button" (click)="remove(i)" [disabled]="lines().length === 1"
                [attr.aria-label]="'Remove line ' + (i + 1)">Remove</button></td>
            </tr>
          }
        </tbody>
        <tfoot><tr><th colspan="3">Total value</th><td class="ui-num">{{ totalValue() | number: '1.2-2' }}</td><td></td></tr></tfoot>
      </table>
      <button class="ui-btn ui-btn-secondary" type="button" (click)="add()">+ Add line</button>

      <label class="ui-field">Remarks<textarea name="remarks" [(ngModel)]="remarks" maxlength="1000" rows="2"></textarea></label>

      @if (errors().length) {
        <ul class="ui-alert" role="alert">@for (e of errors(); track e) { <li>{{ e }}</li> }</ul>
      }
      @if (result(); as r) {
        <p class="ui-success" role="status">
          Recorded {{ r.transactions.length }} line{{ r.transactions.length === 1 ? '' : 's' }}{{ r.referenceNumber ? ' against ' + r.referenceNumber : '' }}.
          <a routerLink="/inventory/stock">View stock</a>
        </p>
      }
      <div class="ui-actions">
        <button class="ui-btn" type="submit" [disabled]="saving()">{{ saving() ? 'Saving…' : 'Record stock' }}</button>
      </div>
    </form>
  `,
})
export class StockInComponent {
  private readonly service = inject(InventoryService);
  private nextKey = 1;

  protected readonly warehouses = signal<Warehouse[]>([]);
  protected readonly lines = signal<StockInLine[]>([this.blank()]);
  protected readonly errors = signal<string[]>([]);
  protected readonly saving = signal(false);
  protected readonly result = signal<StockInResult | null>(null);
  protected readonly totalValue = computed(() => this.lines().reduce((sum, l) => sum + (l.quantity ?? 0) * (l.unitCost ?? 0), 0));
  protected readonly maxDate = today();
  protected readonly qty = formatQuantity;

  protected warehouseId = '';
  protected transactionType: 'stock_in' | 'opening_stock' = 'stock_in';
  protected transactionDate = today();
  protected referenceNumber = '';
  protected remarks = '';

  constructor() {
    this.service.warehouses().subscribe({
      next: (list) => {
        this.warehouses.set(list);
        this.warehouseId = (list.find((w) => w.isDefault) ?? list[0])?.warehouseId ?? '';
      },
      error: (error: unknown) => this.errors.set([apiErrorMessage(error, 'Warehouses could not be loaded.')]),
    });
  }

  protected add(): void {
    this.lines.update((lines) => [...lines, this.blank()]);
  }

  protected remove(index: number): void {
    this.lines.update((lines) => lines.filter((_, i) => i !== index));
  }

  protected update(index: number, patch: Partial<StockInLine>): void {
    this.lines.update((lines) => lines.map((line, i) => (i === index ? { ...line, ...patch } : line)));
  }

  protected save(): void {
    this.result.set(null);
    const lines = this.lines();
    const errors = lineErrors(lines.map((l) => ({ productSkuId: l.sku?.productSkuId ?? null, quantity: l.quantity, unitCost: l.unitCost })));
    if (!this.warehouseId) errors.unshift('Choose a warehouse.');
    if (this.transactionDate > this.maxDate) errors.push('The date cannot be in the future.');
    this.errors.set(errors);
    if (errors.length) return;

    this.saving.set(true);
    this.service.stockIn({
      warehouseId: this.warehouseId,
      transactionType: this.transactionType,
      transactionDate: this.transactionDate || null,
      referenceNumber: this.referenceNumber.trim() || null,
      remarks: this.remarks.trim() || null,
      items: lines.map((l) => ({ productSkuId: l.sku!.productSkuId, quantity: l.quantity!, unitCost: l.unitCost! })),
    }).subscribe({
      next: (result) => {
        this.saving.set(false);
        this.result.set(result);
        this.lines.set([this.blank()]);
        this.referenceNumber = '';
        this.remarks = '';
      },
      error: (error: unknown) => {
        this.saving.set(false);
        this.errors.set([apiErrorMessage(error, 'The stock could not be recorded.')]);
      },
    });
  }

  private blank(): StockInLine {
    return { key: this.nextKey++, sku: null, quantity: null, unitCost: 0 };
  }
}
