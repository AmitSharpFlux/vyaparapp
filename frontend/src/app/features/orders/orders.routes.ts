import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/guards/permission.guard';
import { OrderPermissions } from './order.models';

export const orderRoutes: Routes = [
  {
    path: '',
    canActivate: [permissionGuard(OrderPermissions.view)],
    loadComponent: () => import('./order-list/order-list.component').then((m) => m.OrderListComponent),
    title: 'Orders | Vyapar',
  },
  {
    path: 'bulk',
    pathMatch: 'full',
    canActivate: [permissionGuard(OrderPermissions.view)],
    loadComponent: () => import('./bulk-order-list/bulk-order-list.component').then((m) => m.BulkOrderListComponent),
    title: 'Bulk orders | Vyapar',
  },
  {
    path: 'bulk/new',
    canActivate: [permissionGuard(OrderPermissions.create)],
    data: { bulkOrder: true },
    loadComponent: () => import('./order-form/order-form.component').then((m) => m.OrderFormComponent),
    title: 'Create bulk order | Vyapar',
  },
  {
    path: 'bulk/:orderId/edit',
    canActivate: [permissionGuard(OrderPermissions.update)],
    data: { bulkOrder: true },
    loadComponent: () => import('./order-form/order-form.component').then((m) => m.OrderFormComponent),
    title: 'Edit bulk order | Vyapar',
  },
  {
    path: 'bulk/:orderId',
    canActivate: [permissionGuard(OrderPermissions.view)],
    loadComponent: () => import('./bulk-order-detail/bulk-order-detail.component').then((m) => m.BulkOrderDetailComponent),
    title: 'Bulk order details | Vyapar',
  },
  {
    path: 'new',
    canActivate: [permissionGuard(OrderPermissions.create)],
    loadComponent: () => import('./order-form/order-form.component').then((m) => m.OrderFormComponent),
    title: 'Create order | Vyapar',
  },
  {
    path: 'offline-drafts',
    canActivate: [permissionGuard(OrderPermissions.create)],
    loadComponent: () => import('./offline/offline-drafts.component').then((m) => m.OfflineDraftsComponent),
    title: 'Offline drafts | Vyapar',
  },
  {
    path: 'confirm',
    canActivate: [permissionGuard(OrderPermissions.confirm)],
    loadComponent: () => import('./order-confirmation/order-confirmation.component').then((m) => m.OrderConfirmationComponent),
    title: 'Order confirmation | Vyapar',
  },
  {
    path: ':orderId/edit',
    canActivate: [permissionGuard(OrderPermissions.update)],
    loadComponent: () => import('./order-form/order-form.component').then((m) => m.OrderFormComponent),
    title: 'Edit draft order | Vyapar',
  },
  {
    path: ':orderId/history',
    canActivate: [permissionGuard(OrderPermissions.view)],
    loadComponent: () => import('./order-history/order-history.component').then((m) => m.OrderHistoryComponent),
    title: 'Order status history | Vyapar',
  },
  {
    path: ':orderId',
    canActivate: [permissionGuard(OrderPermissions.view)],
    loadComponent: () => import('./order-detail/order-detail.component').then((m) => m.OrderDetailComponent),
    title: 'Order details | Vyapar',
  },
];
