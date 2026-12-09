import { Component, computed, inject } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { InventoryPermissions } from '../inventory.models';

/** Tabs across the inventory screens, filtered by permission. */
@Component({
  selector: 'app-inventory-nav',
  imports: [RouterLink, RouterLinkActive],
  template: `
    <nav class="ui-toolbar inventory-nav" aria-label="Inventory">
      @for (link of links(); track link.path) {
        <a class="ui-btn ui-btn-secondary" [routerLink]="link.path" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: true }"
           ariaCurrentWhenActive="page">{{ link.label }}</a>
      }
    </nav>
  `,
  styles: [`.inventory-nav { flex-wrap: wrap; gap: .5rem; margin-bottom: 1rem; } .inventory-nav a.active { font-weight: 700; text-decoration: underline; }`],
})
export class InventoryNavComponent {
  private readonly auth = inject(AuthenticationService);
  protected readonly links = computed(() =>
    [
      { path: '/inventory', label: 'Dashboard', permission: InventoryPermissions.view },
      { path: '/inventory/stock', label: 'Stock', permission: InventoryPermissions.view },
      { path: '/inventory/stock-in', label: 'Stock in', permission: InventoryPermissions.stockIn },
      { path: '/inventory/adjustments', label: 'Adjustments', permission: InventoryPermissions.view },
      { path: '/inventory/transfers', label: 'Transfers', permission: InventoryPermissions.view },
      { path: '/inventory/history', label: 'History', permission: InventoryPermissions.view },
      { path: '/inventory/low-stock', label: 'Low stock', permission: InventoryPermissions.view },
      { path: '/inventory/valuation', label: 'Valuation', permission: InventoryPermissions.valuation },
      { path: '/inventory/warehouses', label: 'Warehouses', permission: InventoryPermissions.view },
      { path: '/inventory/settings', label: 'Settings', permission: [InventoryPermissions.manage, InventoryPermissions.shopSettings] },
    ].filter((link) => [link.permission].flat().some((code) => this.auth.hasPermission(code))),
  );
}
