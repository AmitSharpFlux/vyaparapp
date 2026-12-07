import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/guards/permission.guard';
import { CataloguePermissions } from './product-category.models';

export const categoryRoutes: Routes = [
  {
    path: '',
    canActivate: [permissionGuard(CataloguePermissions.view)],
    loadComponent: () => import('./product-category-list/product-category-list.component').then((m) => m.ProductCategoryListComponent),
    title: 'Categories | Vyapar',
  },
  {
    path: 'tree',
    canActivate: [permissionGuard(CataloguePermissions.view)],
    loadComponent: () => import('./product-category-tree/product-category-tree.component').then((m) => m.ProductCategoryTreeComponent),
    title: 'Category tree | Vyapar',
  },
  {
    path: 'new',
    canActivate: [permissionGuard(CataloguePermissions.manageCategories)],
    loadComponent: () => import('./product-category-form/product-category-form.component').then((m) => m.ProductCategoryFormComponent),
    title: 'Add category | Vyapar',
  },
  {
    path: ':categoryId/edit',
    canActivate: [permissionGuard(CataloguePermissions.manageCategories)],
    loadComponent: () => import('./product-category-form/product-category-form.component').then((m) => m.ProductCategoryFormComponent),
    title: 'Edit category | Vyapar',
  },
];
