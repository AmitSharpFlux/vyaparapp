import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/guards/permission.guard';
import { CataloguePermissions } from '../categories/product-category.models';
import { SkuPermissions } from './product-sku.models';

export const productRoutes: Routes = [
  {
    path: '',
    canActivate: [permissionGuard(CataloguePermissions.view)],
    loadComponent: () => import('./product-list/product-list.component').then((m) => m.ProductListComponent),
    title: 'Products | Vyapar',
  },
  {
    path: 'new',
    canActivate: [permissionGuard(CataloguePermissions.create)],
    loadComponent: () => import('./product-form/product-form.component').then((m) => m.ProductFormComponent),
    title: 'Add product | Vyapar',
  },
  {
    path: 'attributes',
    canActivate: [permissionGuard(CataloguePermissions.view)],
    loadComponent: () => import('./product-attribute-list/product-attribute-list.component').then((m) => m.ProductAttributeListComponent),
    title: 'Product attributes | Vyapar',
  },
  {
    path: 'units',
    canActivate: [permissionGuard(CataloguePermissions.view)],
    loadComponent: () => import('./unit-management/unit-management.component').then((m) => m.UnitManagementComponent),
    title: 'Units | Vyapar',
  },
  {
    path: 'skus',
    canActivate: [permissionGuard(SkuPermissions.viewSkus)],
    loadComponent: () => import('./sku-search/sku-search.component').then((m) => m.SkuSearchComponent),
    title: 'Find SKU | Vyapar',
  },
  {
    path: ':productId/variants/new',
    canActivate: [permissionGuard(SkuPermissions.manageVariants)],
    loadComponent: () => import('./product-variant-form/product-variant-form.component').then((m) => m.ProductVariantFormComponent),
    title: 'Add variant | Vyapar',
  },
  {
    path: ':productId/variants/:variantId/edit',
    canActivate: [permissionGuard(SkuPermissions.manageVariants)],
    loadComponent: () => import('./product-variant-form/product-variant-form.component').then((m) => m.ProductVariantFormComponent),
    title: 'Edit variant | Vyapar',
  },
  {
    path: ':productId/skus/new',
    canActivate: [permissionGuard(SkuPermissions.manageSkus)],
    loadComponent: () => import('./product-sku-form/product-sku-form.component').then((m) => m.ProductSkuFormComponent),
    title: 'Add SKU | Vyapar',
  },
  {
    path: ':productId/skus/:skuId/edit',
    canActivate: [permissionGuard(SkuPermissions.manageSkus)],
    loadComponent: () => import('./product-sku-form/product-sku-form.component').then((m) => m.ProductSkuFormComponent),
    title: 'Edit SKU | Vyapar',
  },
  {
    path: ':productId/edit',
    canActivate: [permissionGuard(CataloguePermissions.update)],
    loadComponent: () => import('./product-form/product-form.component').then((m) => m.ProductFormComponent),
    title: 'Edit product | Vyapar',
  },
  {
    path: ':productId',
    canActivate: [permissionGuard(CataloguePermissions.view)],
    loadComponent: () => import('./product-details/product-details.component').then((m) => m.ProductDetailsComponent),
    title: 'Product | Vyapar',
  },
];
