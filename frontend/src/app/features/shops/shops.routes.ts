import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/guards/permission.guard';
import { ShopPermissions } from './shop.models';

export const shopRoutes: Routes = [
  {
    path: '',
    canActivate: [permissionGuard(ShopPermissions.view)],
    loadComponent: () => import('./shop-list/shop-list.component').then((m) => m.ShopListComponent),
    title: 'Shops | Vyapar',
  },
  {
    path: 'new',
    canActivate: [permissionGuard(ShopPermissions.manage)],
    loadComponent: () => import('./shop-registration/shop-registration.component').then((m) => m.ShopRegistrationComponent),
    title: 'Add shop | Vyapar',
  },
  {
    path: ':shopId/settings',
    canActivate: [permissionGuard(ShopPermissions.view)],
    loadComponent: () => import('./shop-settings/shop-settings.component').then((m) => m.ShopSettingsComponent),
    title: 'Shop settings | Vyapar',
  },
  {
    path: ':shopId/edit',
    canActivate: [permissionGuard(ShopPermissions.manage)],
    loadComponent: () => import('./shop-edit/shop-edit.component').then((m) => m.ShopEditComponent),
    title: 'Edit shop | Vyapar',
  },
  {
    path: ':shopId',
    canActivate: [permissionGuard(ShopPermissions.view)],
    loadComponent: () => import('./shop-profile/shop-profile.component').then((m) => m.ShopProfileComponent),
    title: 'Shop | Vyapar',
  },
];
