import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/guards/permission.guard';
import { BillingPermissions } from '../billing/billing.models';

export const paymentRoutes: Routes = [
  {
    path: '',
    canActivate: [permissionGuard(BillingPermissions.paymentsView)],
    loadComponent: () => import('./payment-list/payment-list.component').then((m) => m.PaymentListComponent),
    title: 'Payments | Vyapar',
  },
  {
    path: 'new',
    canActivate: [permissionGuard(BillingPermissions.paymentsRecord)],
    loadComponent: () => import('./payment-entry/payment-entry.component').then((m) => m.PaymentEntryComponent),
    title: 'Record payment | Vyapar',
  },
  {
    path: 'outstanding',
    canActivate: [permissionGuard(BillingPermissions.invoicesView)],
    loadComponent: () => import('./outstanding-invoices/outstanding-invoices.component').then((m) => m.OutstandingInvoicesComponent),
    title: 'Outstanding invoices | Vyapar',
  },
  {
    path: 'customers',
    canActivate: [permissionGuard(BillingPermissions.invoicesView)],
    loadComponent: () => import('./customer-balances/customer-balances.component').then((m) => m.CustomerBalancesComponent),
    title: 'Customer balances | Vyapar',
  },
  {
    path: 'customers/:customerId',
    canActivate: [permissionGuard(BillingPermissions.invoicesView)],
    loadComponent: () =>
      import('./customer-payment-summary/customer-payment-summary.component').then((m) => m.CustomerPaymentSummaryComponent),
    title: 'Customer account | Vyapar',
  },
  {
    path: 'methods',
    canActivate: [permissionGuard(BillingPermissions.paymentsView)],
    loadComponent: () => import('./payment-methods/payment-methods.component').then((m) => m.PaymentMethodsComponent),
    title: 'Payment methods | Vyapar',
  },
  {
    path: ':paymentId',
    canActivate: [permissionGuard(BillingPermissions.paymentsView)],
    loadComponent: () => import('./payment-detail/payment-detail.component').then((m) => m.PaymentDetailComponent),
    title: 'Payment | Vyapar',
  },
];
