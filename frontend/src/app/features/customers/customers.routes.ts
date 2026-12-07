import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/guards/permission.guard';
import { CustomerPermissions } from './customer.models';

export const customerRoutes: Routes = [
  {
    path: '',
    canActivate: [permissionGuard(CustomerPermissions.view)],
    loadComponent: () => import('./customer-list/customer-list.component').then((m) => m.CustomerListComponent),
    title: 'Customers | Vyapar',
  },
  {
    path: 'new',
    canActivate: [permissionGuard(CustomerPermissions.create)],
    loadComponent: () => import('./customer-form/customer-form.component').then((m) => m.CustomerFormComponent),
    title: 'Add customer | Vyapar',
  },
  {
    path: 'import',
    canActivate: [permissionGuard(CustomerPermissions.import, CustomerPermissions.export)],
    loadComponent: () => import('./customer-import/customer-import.component').then((m) => m.CustomerImportComponent),
    title: 'Import customers | Vyapar',
  },
  {
    path: ':customerId/edit',
    canActivate: [permissionGuard(CustomerPermissions.update)],
    loadComponent: () => import('./customer-form/customer-form.component').then((m) => m.CustomerFormComponent),
    title: 'Edit customer | Vyapar',
  },
  {
    path: ':customerId',
    canActivate: [permissionGuard(CustomerPermissions.view)],
    loadComponent: () => import('./customer-details/customer-details.component').then((m) => m.CustomerDetailsComponent),
    title: 'Customer | Vyapar',
  },
];
