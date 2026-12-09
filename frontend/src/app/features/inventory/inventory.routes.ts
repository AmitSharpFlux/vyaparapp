import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/guards/permission.guard';
import { InventoryPermissions } from './inventory.models';

export const inventoryRoutes: Routes = [
  {
    path: '',
    canActivate: [permissionGuard(InventoryPermissions.view)],
    loadComponent: () => import('./inventory-dashboard/inventory-dashboard.component').then((m) => m.InventoryDashboardComponent),
    title: 'Inventory | Vyapar',
  },
  {
    path: 'stock',
    canActivate: [permissionGuard(InventoryPermissions.view)],
    loadComponent: () => import('./stock-overview/stock-overview.component').then((m) => m.StockOverviewComponent),
    title: 'Stock | Vyapar',
  },
  {
    path: 'stock-in',
    canActivate: [permissionGuard(InventoryPermissions.stockIn)],
    loadComponent: () => import('./stock-in/stock-in.component').then((m) => m.StockInComponent),
    title: 'Stock in | Vyapar',
  },
  {
    path: 'adjustments',
    canActivate: [permissionGuard(InventoryPermissions.view)],
    loadComponent: () => import('./stock-adjustments/stock-adjustments.component').then((m) => m.StockAdjustmentsComponent),
    title: 'Stock adjustments | Vyapar',
  },
  {
    path: 'transfers',
    canActivate: [permissionGuard(InventoryPermissions.view)],
    loadComponent: () => import('./warehouse-transfers/warehouse-transfers.component').then((m) => m.WarehouseTransfersComponent),
    title: 'Warehouse transfers | Vyapar',
  },
  {
    path: 'history',
    canActivate: [permissionGuard(InventoryPermissions.view)],
    loadComponent: () => import('./transaction-history/transaction-history.component').then((m) => m.TransactionHistoryComponent),
    title: 'Stock history | Vyapar',
  },
  {
    path: 'low-stock',
    canActivate: [permissionGuard(InventoryPermissions.view)],
    loadComponent: () => import('./low-stock-report/low-stock-report.component').then((m) => m.LowStockReportComponent),
    title: 'Low stock | Vyapar',
  },
  {
    path: 'valuation',
    canActivate: [permissionGuard(InventoryPermissions.valuation)],
    loadComponent: () => import('./valuation-report/valuation-report.component').then((m) => m.ValuationReportComponent),
    title: 'Stock valuation | Vyapar',
  },
  {
    path: 'warehouses',
    canActivate: [permissionGuard(InventoryPermissions.view)],
    loadComponent: () => import('./warehouses/warehouses.component').then((m) => m.WarehousesComponent),
    title: 'Warehouses | Vyapar',
  },
  {
    path: 'settings',
    canActivate: [permissionGuard(InventoryPermissions.manage, InventoryPermissions.shopSettings)],
    loadComponent: () => import('./inventory-settings/inventory-settings.component').then((m) => m.InventorySettingsComponent),
    title: 'Inventory settings | Vyapar',
  },
];
