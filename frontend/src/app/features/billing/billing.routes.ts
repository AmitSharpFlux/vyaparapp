import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/guards/permission.guard';
import { BillingPermissions } from './billing.models';

export const billingRoutes: Routes = [
  {
    path: '',
    canActivate: [permissionGuard(BillingPermissions.invoicesView)],
    loadComponent: () => import('./invoice-list/invoice-list.component').then((m) => m.InvoiceListComponent),
    title: 'Invoices | Vyapar',
  },
  {
    path: 'numbering',
    canActivate: [permissionGuard(BillingPermissions.invoicesView)],
    loadComponent: () => import('./invoice-numbering/invoice-numbering.component').then((m) => m.InvoiceNumberingComponent),
    title: 'Invoice numbering | Vyapar',
  },
  {
    path: 'generate/:orderId',
    canActivate: [permissionGuard(BillingPermissions.invoicesCreate)],
    loadComponent: () => import('./invoice-generate/invoice-generate.component').then((m) => m.InvoiceGenerateComponent),
    title: 'Generate invoice | Vyapar',
  },
  {
    path: ':invoiceId/pdf',
    canActivate: [permissionGuard(BillingPermissions.invoicesView)],
    loadComponent: () => import('./invoice-pdf-preview/invoice-pdf-preview.component').then((m) => m.InvoicePdfPreviewComponent),
    title: 'Invoice PDF | Vyapar',
  },
  {
    path: ':invoiceId',
    canActivate: [permissionGuard(BillingPermissions.invoicesView)],
    loadComponent: () => import('./invoice-detail/invoice-detail.component').then((m) => m.InvoiceDetailComponent),
    title: 'Invoice | Vyapar',
  },
];
