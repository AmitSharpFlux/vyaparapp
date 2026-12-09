import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { apiErrorMessage } from '../../billing/billing.models';
import { InventoryPermissions, Warehouse, WarehouseInput } from '../inventory.models';
import { InventoryService } from '../inventory.service';
import { InventoryNavComponent } from '../shared/inventory-nav.component';

@Component({
  selector: 'app-warehouses',
  imports: [ReactiveFormsModule, RouterLink, InventoryNavComponent],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">Inventory</p>
        <h1>Warehouses</h1>
        <p>Places where stock is kept. Orders and returns use the default warehouse.</p>
      </div>
      @if (canManage() && !editing()) {
        <div class="ui-actions"><button class="ui-btn" type="button" (click)="startCreate()">+ New warehouse</button></div>
      }
    </header>
    <app-inventory-nav />

    @if (editing(); as mode) {
      <form class="ui-card" [formGroup]="form" (ngSubmit)="save()" aria-labelledby="warehouse-form-title">
        <h2 id="warehouse-form-title">{{ mode === 'new' ? 'New warehouse' : 'Edit warehouse' }}</h2>
        <div class="ui-form-grid">
          <label class="ui-field">Code<input formControlName="warehouseCode" maxlength="20" placeholder="GODOWN-2" />
            <small class="ui-muted">Letters, digits, - and _. Stored in capitals.</small></label>
          <label class="ui-field">Name<input formControlName="warehouseName" maxlength="150" /></label>
          <label class="ui-field">Address line 1<input formControlName="addressLine1" maxlength="250" /></label>
          <label class="ui-field">Address line 2<input formControlName="addressLine2" maxlength="250" /></label>
          <label class="ui-field">City<input formControlName="city" maxlength="100" /></label>
          <label class="ui-field">State<input formControlName="state" maxlength="100" /></label>
          <label class="ui-field">PIN code<input formControlName="postalCode" maxlength="10" /></label>
          <label class="ui-field">Contact person<input formControlName="contactName" maxlength="150" /></label>
          <label class="ui-field">Contact phone<input formControlName="contactPhone" maxlength="20" /></label>
          <label class="ui-field">Contact email<input formControlName="contactEmail" type="email" maxlength="255" /></label>
        </div>
        @if (formError()) { <p class="ui-alert" role="alert">{{ formError() }}</p> }
        <div class="ui-actions">
          <button class="ui-btn" type="submit" [disabled]="saving()">{{ saving() ? 'Saving…' : 'Save warehouse' }}</button>
          <button class="ui-btn ui-btn-secondary" type="button" (click)="editing.set(null)">Cancel</button>
        </div>
      </form>
    }

    <section class="ui-card">
      <label class="ui-check"><input type="checkbox" [checked]="showInactive()" (change)="showInactive.set(!showInactive()); load()" /> Show inactive</label>
      @if (error()) { <p class="ui-alert" role="alert">{{ error() }}</p> }
      @if (list(); as items) {
        @if (items.length) {
          <table class="ui-table ui-table-stack">
            <thead><tr><th>Code</th><th>Name</th><th>Address</th><th>Contact</th><th>Status</th><th></th></tr></thead>
            <tbody>
              @for (w of items; track w.warehouseId) {
                <tr>
                  <td>{{ w.warehouseCode }}</td>
                  <td data-label="Name">{{ w.warehouseName }} @if (w.isDefault) { <span class="ui-badge">Default</span> }</td>
                  <td data-label="Address">{{ address(w) || '—' }}</td>
                  <td data-label="Contact">{{ contact(w) || '—' }}</td>
                  <td data-label="Status"><span [class]="w.isActive ? 'ui-badge' : 'ui-badge ui-badge-danger'">{{ w.isActive ? 'Active' : 'Inactive' }}</span></td>
                  <td>
                    <div class="ui-actions">
                      <a class="ui-btn ui-btn-secondary" routerLink="/inventory/stock" [queryParams]="{ warehouse: w.warehouseId }">Stock</a>
                      @if (canManage()) {
                        <button class="ui-btn ui-btn-secondary" type="button" (click)="startEdit(w)">Edit</button>
                        @if (!w.isDefault) {
                          <button class="ui-btn ui-btn-secondary" type="button" [disabled]="saving()" (click)="toggle(w)">{{ w.isActive ? 'Deactivate' : 'Activate' }}</button>
                        }
                      }
                    </div>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        } @else {
          <div class="ui-empty"><strong>No warehouses yet.</strong>Turning on inventory creates a main warehouse automatically.</div>
        }
      } @else if (!error()) {
        <p class="ui-muted" aria-live="polite">Loading warehouses…</p>
      }
    </section>
  `,
})
export class WarehousesComponent {
  private readonly service = inject(InventoryService);
  private readonly auth = inject(AuthenticationService);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly canManage = () => this.auth.hasPermission(InventoryPermissions.manage);
  protected readonly list = signal<Warehouse[] | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly formError = signal<string | null>(null);
  protected readonly showInactive = signal(false);
  protected readonly saving = signal(false);
  /** 'new', the id of the warehouse being edited, or null. */
  protected readonly editing = signal<string | null>(null);
  protected readonly form = this.fb.group({
    warehouseCode: ['', [Validators.required, Validators.maxLength(20), Validators.pattern(/^[A-Za-z0-9_-]+$/)]],
    warehouseName: ['', [Validators.required, Validators.maxLength(150)]],
    addressLine1: '', addressLine2: '', city: '', state: '', postalCode: '',
    contactName: '', contactPhone: '', contactEmail: ['', Validators.email],
  });

  constructor() {
    this.load();
  }

  protected load(): void {
    this.error.set(null);
    this.service.warehouses(this.showInactive()).subscribe({
      next: (items) => this.list.set(items),
      error: (error: unknown) => this.error.set(apiErrorMessage(error, 'Warehouses could not be loaded.')),
    });
  }

  protected address(w: Warehouse): string {
    return [w.addressLine1, w.addressLine2, w.city, w.state, w.postalCode].filter(Boolean).join(', ');
  }

  protected contact(w: Warehouse): string {
    return [w.contactName, w.contactPhone, w.contactEmail].filter(Boolean).join(' · ');
  }

  protected startCreate(): void {
    this.form.reset();
    this.formError.set(null);
    this.editing.set('new');
  }

  protected startEdit(w: Warehouse): void {
    this.form.reset({
      warehouseCode: w.warehouseCode, warehouseName: w.warehouseName, addressLine1: w.addressLine1 ?? '', addressLine2: w.addressLine2 ?? '',
      city: w.city ?? '', state: w.state ?? '', postalCode: w.postalCode ?? '', contactName: w.contactName ?? '',
      contactPhone: w.contactPhone ?? '', contactEmail: w.contactEmail ?? '',
    });
    this.formError.set(null);
    this.editing.set(w.warehouseId);
  }

  protected save(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.formError.set('Enter a code (letters, digits, - or _), a name, and a valid email if given.');
      return;
    }
    const raw = this.form.getRawValue();
    const input: WarehouseInput = Object.fromEntries(
      Object.entries(raw).map(([key, value]) => [key, value.trim() || null]),
    ) as unknown as WarehouseInput;
    const target = this.editing();
    this.saving.set(true);
    const request = target === 'new' ? this.service.createWarehouse(input) : this.service.updateWarehouse(target!, input);
    request.subscribe({
      next: () => {
        this.saving.set(false);
        this.editing.set(null);
        this.load();
      },
      error: (error: unknown) => {
        this.saving.set(false);
        this.formError.set(apiErrorMessage(error, 'The warehouse could not be saved.'));
      },
    });
  }

  protected toggle(w: Warehouse): void {
    this.saving.set(true);
    this.error.set(null);
    this.service.setWarehouseActive(w.warehouseId, !w.isActive).subscribe({
      next: () => {
        this.saving.set(false);
        this.load();
      },
      error: (error: unknown) => {
        this.saving.set(false);
        this.error.set(apiErrorMessage(error, 'The warehouse could not be updated.'));
      },
    });
  }
}
