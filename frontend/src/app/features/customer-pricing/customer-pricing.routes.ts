import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/guards/permission.guard';
import { CustomerPricingPermissions } from './customer-pricing.models';

export const customerPricingRoutes: Routes = [
  {
    path: '',
    canActivate: [permissionGuard(CustomerPricingPermissions.view)],
    loadComponent: () => import('./customer-pricing-list/customer-pricing-list.component').then((m) => m.CustomerPricingListComponent),
    title: 'Customer pricing | Vyapar',
  },
  {
    path: 'types',
    canActivate: [permissionGuard(CustomerPricingPermissions.view)],
    loadComponent: () => import('./customer-type-pricing/customer-type-pricing.component').then((m) => m.CustomerTypePricingComponent),
    title: 'Customer type pricing | Vyapar',
  },
  {
    path: 'history',
    canActivate: [permissionGuard(CustomerPricingPermissions.history)],
    loadComponent: () => import('./customer-pricing-history/customer-pricing-history.component').then((m) => m.CustomerPricingHistoryComponent),
    title: 'Customer pricing history | Vyapar',
  },
  {
    path: ':customerId',
    canActivate: [permissionGuard(CustomerPricingPermissions.view)],
    loadComponent: () => import('./customer-pricing-list/customer-pricing-list.component').then((m) => m.CustomerPricingListComponent),
    title: 'Customer pricing | Vyapar',
  },
];
