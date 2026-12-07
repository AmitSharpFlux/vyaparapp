import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/guards/permission.guard';
import { PricingPermissions } from './pricing.models';

export const pricingRoutes: Routes = [
  {
    path: '',
    canActivate: [permissionGuard(PricingPermissions.view)],
    loadComponent: () => import('./price-list/price-list.component').then((m) => m.PriceListComponent),
    title: 'Price lists | Vyapar',
  },
  {
    path: 'new',
    canActivate: [permissionGuard(PricingPermissions.manage)],
    loadComponent: () => import('./price-list-form/price-list-form.component').then((m) => m.PriceListFormComponent),
    title: 'New price list | Vyapar',
  },
  {
    path: 'history',
    canActivate: [permissionGuard(PricingPermissions.history)],
    loadComponent: () => import('./sku-price-history/sku-price-history.component').then((m) => m.SkuPriceHistoryComponent),
    title: 'Price history | Vyapar',
  },
  {
    path: ':priceListId/edit',
    canActivate: [permissionGuard(PricingPermissions.manage)],
    loadComponent: () => import('./price-list-form/price-list-form.component').then((m) => m.PriceListFormComponent),
    title: 'Edit price list | Vyapar',
  },
  {
    path: ':priceListId/bulk',
    canActivate: [permissionGuard(PricingPermissions.bulk)],
    loadComponent: () => import('./bulk-price-update/bulk-price-update.component').then((m) => m.BulkPriceUpdateComponent),
    title: 'Bulk price update | Vyapar',
  },
  {
    path: ':priceListId/import',
    canActivate: [permissionGuard(PricingPermissions.import, PricingPermissions.export)],
    loadComponent: () => import('./price-import/price-import.component').then((m) => m.PriceImportComponent),
    title: 'Import prices | Vyapar',
  },
  {
    path: ':priceListId',
    canActivate: [permissionGuard(PricingPermissions.view)],
    loadComponent: () => import('./price-list-items/price-list-items.component').then((m) => m.PriceListItemsComponent),
    title: 'Prices | Vyapar',
  },
];
