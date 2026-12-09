import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { toQueryParams } from '../billing/billing.models';
import {
  AdjustmentInput,
  DocumentSearch,
  InventoryDashboard,
  InventorySettings,
  InventoryTransaction,
  PagedResult,
  SkuStock,
  StockAdjustment,
  StockInInput,
  StockInResult,
  StockLevel,
  StockSearch,
  TransactionSearch,
  TransferInput,
  Valuation,
  Warehouse,
  WarehouseInput,
  WarehouseTransfer,
} from './inventory.models';

@Injectable({ providedIn: 'root' })
export class InventoryService {
  private readonly http = inject(HttpClient);
  private readonly api = environment.apiBaseUrl;

  // settings and warehouses
  settings(): Observable<InventorySettings> {
    return this.http.get<InventorySettings>(`${this.api}/inventory/settings`);
  }

  updateSettings(input: InventorySettings): Observable<InventorySettings> {
    return this.http.put<InventorySettings>(`${this.api}/inventory/settings`, input);
  }

  warehouses(includeInactive = false): Observable<Warehouse[]> {
    return this.http.get<Warehouse[]>(`${this.api}/warehouses`, { params: toQueryParams({ includeInactive: includeInactive || undefined }) });
  }

  createWarehouse(input: WarehouseInput): Observable<Warehouse> {
    return this.http.post<Warehouse>(`${this.api}/warehouses`, input);
  }

  updateWarehouse(warehouseId: string, input: WarehouseInput): Observable<Warehouse> {
    return this.http.put<Warehouse>(`${this.api}/warehouses/${warehouseId}`, input);
  }

  setWarehouseActive(warehouseId: string, active: boolean): Observable<Warehouse> {
    return this.http.post<Warehouse>(`${this.api}/warehouses/${warehouseId}/${active ? 'activate' : 'deactivate'}`, {});
  }

  // stock
  dashboard(): Observable<InventoryDashboard> {
    return this.http.get<InventoryDashboard>(`${this.api}/inventory/dashboard`);
  }

  stock(criteria: StockSearch): Observable<PagedResult<StockLevel>> {
    return this.http.get<PagedResult<StockLevel>>(`${this.api}/inventory/stock`, { params: toQueryParams(criteria) });
  }

  skuStock(productSkuId: string): Observable<SkuStock> {
    return this.http.get<SkuStock>(`${this.api}/inventory/stock/skus/${productSkuId}`);
  }

  stockIn(input: StockInInput): Observable<StockInResult> {
    return this.http.post<StockInResult>(`${this.api}/inventory/stock-in`, input);
  }

  setThresholds(items: { productSkuId: string; warehouseId: string; minimumQuantity: number | null }[]): Observable<StockLevel[]> {
    return this.http.put<StockLevel[]>(`${this.api}/inventory/thresholds`, { items });
  }

  lowStock(warehouseId: string | undefined, page: number, pageSize: number): Observable<PagedResult<StockLevel>> {
    return this.http.get<PagedResult<StockLevel>>(`${this.api}/inventory/low-stock`, { params: toQueryParams({ warehouseId, page, pageSize }) });
  }

  transactions(criteria: TransactionSearch): Observable<PagedResult<InventoryTransaction>> {
    return this.http.get<PagedResult<InventoryTransaction>>(`${this.api}/inventory/transactions`, { params: toQueryParams(criteria) });
  }

  valuation(warehouseId?: string, asOf?: string): Observable<Valuation> {
    return this.http.get<Valuation>(`${this.api}/inventory/valuation`, { params: toQueryParams({ warehouseId, asOf }) });
  }

  // adjustments
  adjustments(criteria: DocumentSearch): Observable<PagedResult<StockAdjustment>> {
    return this.http.get<PagedResult<StockAdjustment>>(`${this.api}/inventory/adjustments`, { params: toQueryParams(criteria) });
  }

  createAdjustment(input: AdjustmentInput): Observable<StockAdjustment> {
    return this.http.post<StockAdjustment>(`${this.api}/inventory/adjustments`, input);
  }

  decideAdjustment(adjustmentId: string, decision: 'approve' | 'reject' | 'cancel', remarks: string | null): Observable<StockAdjustment> {
    return this.http.post<StockAdjustment>(`${this.api}/inventory/adjustments/${adjustmentId}/${decision}`, { remarks });
  }

  // transfers
  transfers(criteria: DocumentSearch): Observable<PagedResult<WarehouseTransfer>> {
    return this.http.get<PagedResult<WarehouseTransfer>>(`${this.api}/inventory/transfers`, { params: toQueryParams(criteria) });
  }

  createTransfer(input: TransferInput): Observable<WarehouseTransfer> {
    return this.http.post<WarehouseTransfer>(`${this.api}/inventory/transfers`, input);
  }

  completeTransfer(transferId: string): Observable<WarehouseTransfer> {
    return this.http.post<WarehouseTransfer>(`${this.api}/inventory/transfers/${transferId}/complete`, {});
  }

  cancelTransfer(transferId: string, reason: string): Observable<WarehouseTransfer> {
    return this.http.post<WarehouseTransfer>(`${this.api}/inventory/transfers/${transferId}/cancel`, { reason });
  }
}
