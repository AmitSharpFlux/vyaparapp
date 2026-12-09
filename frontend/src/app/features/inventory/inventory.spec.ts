import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { environment } from '../../../environments/environment';
import { AuthenticationService } from '../../core/auth/authentication.service';
import { InventoryDashboardComponent } from './inventory-dashboard/inventory-dashboard.component';
import {
  adjustmentChange,
  formatQuantity,
  InventoryDashboard,
  lineErrors,
  needsApproval,
  signed,
  statusBadge,
  transactionTypeLabel,
  validQuantity,
} from './inventory.models';
import { InventoryService } from './inventory.service';
import { StockInComponent } from './stock-in/stock-in.component';

const api = environment.apiBaseUrl;

describe('inventory helpers', () => {
  it('accepts positive quantities with at most 4 decimals', () => {
    expect(validQuantity(1)).toBe(true);
    expect(validQuantity(0.0001)).toBe(true);
    expect(validQuantity(0)).toBe(false);
    expect(validQuantity(-2)).toBe(false);
    expect(validQuantity(1.00001)).toBe(false);
    expect(validQuantity(null)).toBe(false);
  });

  it('works out the change an adjustment makes', () => {
    expect(adjustmentChange('physical_count', 10, null, 8)).toBe(-2);
    expect(adjustmentChange('physical_count', 10, null, 12)).toBe(2);
    expect(adjustmentChange('physical_count', 10, null, null)).toBeNull();
    expect(adjustmentChange('increase', 10, 3, null)).toBe(3);
    expect(adjustmentChange('decrease', 10, 3, null)).toBe(-3);
    expect(adjustmentChange('mark_damaged', 10, 1, null)).toBe(-1);
    expect(adjustmentChange('decrease', 10, 0, null)).toBeNull();
  });

  it('holds only stock-reducing adjustments for approval', () => {
    expect(needsApproval(true, 5, 'increase')).toBe(false);
    expect(needsApproval(true, 2, 'physical_count')).toBe(false);
    expect(needsApproval(true, -2, 'physical_count')).toBe(true);
    expect(needsApproval(true, -1, 'decrease')).toBe(true);
    expect(needsApproval(true, -1, 'mark_defective')).toBe(true);
    expect(needsApproval(false, -1, 'decrease')).toBe(false);
  });

  it('validates stock-in and transfer lines', () => {
    expect(lineErrors([{ productSkuId: 'a', quantity: 2, unitCost: 10 }])).toEqual([]);
    expect(lineErrors([])).toEqual(['Add at least one SKU.']);
    const errors = lineErrors([
      { productSkuId: 'a', quantity: 2, unitCost: 10 },
      { productSkuId: 'a', quantity: 0, unitCost: -1 },
      { productSkuId: null, quantity: 1 },
    ]);
    expect(errors).toContain('Line 2: this SKU is already listed.');
    expect(errors).toContain('Line 2: enter a positive quantity with at most 4 decimal places.');
    expect(errors).toContain('Line 2: enter a unit cost of zero or more.');
    expect(errors).toContain('Line 3: choose a SKU.');
  });

  it('formats quantities and labels', () => {
    expect(signed(5)).toBe('+5');
    expect(signed(-2.5)).toBe('−2.5');
    expect(formatQuantity(1.23456789)).toBe('1.2346');
    expect(transactionTypeLabel('reservation_release')).toBe('Reservation released');
    expect(transactionTypeLabel('something_new')).toBe('something new');
    expect(statusBadge('pending_approval')).toContain('ui-badge-gold');
    expect(statusBadge('cancelled')).toContain('ui-badge-danger');
    expect(statusBadge('applied')).toBe('ui-badge');
  });
});

describe('InventoryService', () => {
  let http: HttpTestingController;
  let service: InventoryService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
    service = TestBed.inject(InventoryService);
  });

  afterEach(() => http.verify());

  it('uses the inventory routes', () => {
    service.settings().subscribe();
    http.expectOne(`${api}/inventory/settings`).flush({});
    service.warehouses(true).subscribe();
    expect(http.expectOne((r) => r.url === `${api}/warehouses`).request.params.get('includeInactive')).toBe('true');
    service.setWarehouseActive('w', false).subscribe();
    http.expectOne(`${api}/warehouses/w/deactivate`).flush({});
    service.stock({ search: 'rice', lowStockOnly: true, page: 1, pageSize: 50 }).subscribe();
    expect(http.expectOne((r) => r.url === `${api}/inventory/stock`).request.params.keys().sort()).toEqual(['lowStockOnly', 'page', 'pageSize', 'search']);
    service.skuStock('s').subscribe();
    http.expectOne(`${api}/inventory/stock/skus/s`).flush({});
    service.stockIn({ warehouseId: 'w', transactionType: 'opening_stock', items: [{ productSkuId: 's', quantity: 2, unitCost: 10 }] }).subscribe();
    expect(http.expectOne(`${api}/inventory/stock-in`).request.body.transactionType).toBe('opening_stock');
    service.setThresholds([{ productSkuId: 's', warehouseId: 'w', minimumQuantity: null }]).subscribe();
    expect(http.expectOne(`${api}/inventory/thresholds`).request.method).toBe('PUT');
    service.decideAdjustment('a', 'reject', 'Wrong count').subscribe();
    expect(http.expectOne(`${api}/inventory/adjustments/a/reject`).request.body).toEqual({ remarks: 'Wrong count' });
    service.cancelTransfer('t', 'Not needed').subscribe();
    expect(http.expectOne(`${api}/inventory/transfers/t/cancel`).request.body).toEqual({ reason: 'Not needed' });
    service.valuation(undefined, '2026-12-01').subscribe();
    expect(http.expectOne((r) => r.url === `${api}/inventory/valuation`).request.params.keys()).toEqual(['asOf']);
    http.match(() => true).forEach((request) => request.flush({}));
  });
});

describe('inventory screens', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: AuthenticationService, useValue: { hasPermission: () => true } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
  });

  it('shows available, reserved, damaged, defective and total separately, and explains when inventory is off', async () => {
    const fixture = TestBed.createComponent(InventoryDashboardComponent);
    const dashboard: InventoryDashboard = {
      inventoryEnabled: false, activeWarehouses: 1, stockedSkus: 2, onHandQuantity: 10, reservedQuantity: 3,
      damagedQuantity: 1, defectiveQuantity: 2, lowStockCount: 0, pendingAdjustments: 0, pendingTransfers: 0,
      lowStockItems: [], recentTransactions: [],
    };
    http.expectOne(`${api}/inventory/dashboard`).flush(dashboard);
    fixture.detectChanges();
    await fixture.whenStable();
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('Inventory is not tracked for this shop.');
    const figures = Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('.inventory-figures div'))
      .map((x) => `${x.querySelector('dt')?.textContent?.trim()} ${x.querySelector('dd')?.textContent?.trim()}`);
    expect(figures).toContain('Available 7');
    expect(figures).toContain('Reserved 3');
    expect(figures).toContain('Damaged 1');
    expect(figures).toContain('Defective 2');
    expect(figures).toContain('Total 13');
  });

  it('refuses to send an incomplete stock-in', async () => {
    const fixture = TestBed.createComponent(StockInComponent);
    http.expectOne((r) => r.url === `${api}/warehouses`).flush([
      { warehouseId: 'w1', warehouseCode: 'MAIN', warehouseName: 'Main', isActive: true, isDefault: true, createdAt: '', updatedAt: '' },
    ]);
    fixture.detectChanges();
    await fixture.whenStable();
    (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    fixture.detectChanges();
    const alert = (fixture.nativeElement as HTMLElement).querySelector('[role=alert]')?.textContent ?? '';
    expect(alert).toContain('Line 1: choose a SKU.');
    http.expectNone(`${api}/inventory/stock-in`);
  });
});
