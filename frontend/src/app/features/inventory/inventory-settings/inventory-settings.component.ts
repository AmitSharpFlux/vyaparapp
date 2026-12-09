import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { apiErrorMessage } from '../../billing/billing.models';
import { InventorySettings, Warehouse } from '../inventory.models';
import { InventoryService } from '../inventory.service';
import { InventoryNavComponent } from '../shared/inventory-nav.component';

@Component({
  selector: 'app-inventory-settings',
  imports: [FormsModule, InventoryNavComponent],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">Inventory</p>
        <h1>Inventory settings</h1>
        <p>Inventory is optional. When it is off, orders, fulfillment, invoices and returns work without any stock checks.</p>
      </div>
    </header>
    <app-inventory-nav />

    @if (settings(); as s) {
      <form class="ui-card" (ngSubmit)="save()">
        <fieldset>
          <legend>Tracking</legend>
          <label class="ui-check"><input type="checkbox" name="enabled" [(ngModel)]="s.inventoryEnabled" (ngModelChange)="onEnabledChange($event)" />
            Track inventory for this shop</label>
          @if (!s.inventoryEnabled) {
            <p class="ui-muted">Turning it on creates a main warehouse if the shop has none. Stock already recorded is kept if you turn it off again.</p>
          }
        </fieldset>

        <fieldset [disabled]="!s.inventoryEnabled">
          <legend>Stock rules</legend>
          <label class="ui-check"><input type="checkbox" name="reserve" [(ngModel)]="s.reserveStockOnConfirmation" />
            Reserve stock when an order is confirmed</label>
          <label class="ui-check"><input type="checkbox" name="negative" [(ngModel)]="s.allowNegativeStock" />
            Allow negative stock (sell more than is recorded)</label>
          <label class="ui-check"><input type="checkbox" name="alerts" [(ngModel)]="s.lowStockAlertsEnabled" />
            Raise low-stock alerts</label>
          <label class="ui-check"><input type="checkbox" name="approval" [(ngModel)]="s.requireAdjustmentApproval" />
            Require approval for adjustments that reduce stock</label>
        </fieldset>

        <fieldset [disabled]="!s.inventoryEnabled">
          <legend>Warehouse and valuation</legend>
          <div class="ui-form-grid">
            <label class="ui-field">Default warehouse
              <select name="defaultWarehouseId" [(ngModel)]="s.defaultWarehouseId">
                @if (!s.defaultWarehouseId) { <option [ngValue]="null">Create a main warehouse</option> }
                @for (w of warehouses(); track w.warehouseId) { <option [ngValue]="w.warehouseId">{{ w.warehouseName }}</option> }
              </select>
            </label>
            <label class="ui-field">Valuation method
              <select name="method" [(ngModel)]="s.stockValuationMethod">
                <option value="weighted_average">Weighted average cost</option>
                <option value="fifo">FIFO (first in, first out)</option>
              </select>
            </label>
          </div>
        </fieldset>

        @if (error()) { <p class="ui-alert" role="alert">{{ error() }}</p> }
        @if (message()) { <p class="ui-success" role="status">{{ message() }}</p> }
        <div class="ui-actions"><button class="ui-btn" type="submit" [disabled]="saving()">{{ saving() ? 'Saving…' : 'Save settings' }}</button></div>
      </form>
    } @else if (error()) {
      <p class="ui-alert" role="alert">{{ error() }}</p>
    } @else {
      <p class="ui-muted" aria-live="polite">Loading settings…</p>
    }
  `,
})
export class InventorySettingsComponent {
  private readonly service = inject(InventoryService);

  protected readonly settings = signal<InventorySettings | null>(null);
  protected readonly warehouses = signal<Warehouse[]>([]);
  protected readonly error = signal<string | null>(null);
  protected readonly message = signal<string | null>(null);
  protected readonly saving = signal(false);

  constructor() {
    this.service.settings().subscribe({
      next: (value) => this.settings.set({ ...value }),
      error: (error: unknown) => this.error.set(apiErrorMessage(error, 'Settings could not be loaded.')),
    });
    this.loadWarehouses();
  }

  protected onEnabledChange(enabled: boolean): void {
    const s = this.settings();
    if (s && !enabled) s.allowNegativeStock = false;
  }

  protected save(): void {
    const s = this.settings();
    if (!s) return;
    this.saving.set(true);
    this.error.set(null);
    this.message.set(null);
    this.service.updateSettings({
      inventoryEnabled: s.inventoryEnabled,
      allowNegativeStock: s.inventoryEnabled && s.allowNegativeStock,
      lowStockAlertsEnabled: s.lowStockAlertsEnabled,
      reserveStockOnConfirmation: s.reserveStockOnConfirmation,
      requireAdjustmentApproval: s.requireAdjustmentApproval,
      stockValuationMethod: s.stockValuationMethod,
      defaultWarehouseId: s.defaultWarehouseId,
    }).subscribe({
      next: (value) => {
        this.saving.set(false);
        this.settings.set({ ...value });
        this.message.set(value.inventoryEnabled
          ? `Saved. Orders and returns use ${value.defaultWarehouseName ?? 'the default warehouse'}.`
          : 'Saved. Inventory is not tracked for this shop.');
        this.loadWarehouses();
      },
      error: (error: unknown) => {
        this.saving.set(false);
        this.error.set(apiErrorMessage(error, 'Settings could not be saved.'));
      },
    });
  }

  private loadWarehouses(): void {
    this.service.warehouses().subscribe({ next: (list) => this.warehouses.set(list), error: () => this.warehouses.set([]) });
  }
}
