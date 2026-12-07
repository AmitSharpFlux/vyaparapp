import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/guards/permission.guard';
import { GstPermissions } from './gst.models';

export const gstRoutes: Routes = [
  {
    path: ':shopId/rates',
    canActivate: [permissionGuard(GstPermissions.view, GstPermissions.manage)],
    loadComponent: () => import('./gst-rates/gst-rates.component').then((m) => m.GstRatesComponent),
    title: 'GST rates | Vyapar',
  },
  {
    path: ':shopId/products',
    canActivate: [permissionGuard(GstPermissions.view, GstPermissions.manage, 'products.view', 'products.skus.view')],
    loadComponent: () => import('./product-tax-configuration/product-tax-configuration.component').then((m) => m.ProductTaxConfigurationComponent),
    title: 'Product GST | Vyapar',
  },
  {
    path: ':shopId/preview',
    canActivate: [permissionGuard(GstPermissions.view, GstPermissions.calculate, 'products.skus.view')],
    loadComponent: () => import('./gst-preview/gst-preview.component').then((m) => m.GstPreviewComponent),
    title: 'GST calculation preview | Vyapar',
  },
];
