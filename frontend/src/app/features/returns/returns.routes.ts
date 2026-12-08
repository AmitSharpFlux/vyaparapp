import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/guards/permission.guard';
import { ReturnPermissions } from './returns.models';

export const returnRoutes: Routes = [
  {
    path: '',
    canActivate: [permissionGuard(ReturnPermissions.view)],
    loadComponent: () => import('./return-list/return-list.component').then((m) => m.ReturnListComponent),
    title: 'Sales returns | Vyapar',
  },
  {
    path: 'new',
    canActivate: [permissionGuard(ReturnPermissions.create)],
    loadComponent: () => import('./return-form/return-form.component').then((m) => m.ReturnFormComponent),
    title: 'New return | Vyapar',
  },
  {
    path: 'credit-notes/:creditNoteId',
    canActivate: [permissionGuard(ReturnPermissions.view)],
    loadComponent: () => import('./credit-note-preview/credit-note-preview.component').then((m) => m.CreditNotePreviewComponent),
    title: 'Credit note | Vyapar',
  },
  {
    path: 'customer-credit/:customerId',
    canActivate: [permissionGuard(ReturnPermissions.creditView)],
    loadComponent: () => import('./customer-credit-ledger/customer-credit-ledger.component').then((m) => m.CustomerCreditLedgerComponent),
    title: 'Customer credit | Vyapar',
  },
  {
    path: ':salesReturnId/edit',
    canActivate: [permissionGuard(ReturnPermissions.create)],
    loadComponent: () => import('./return-form/return-form.component').then((m) => m.ReturnFormComponent),
    title: 'Edit return | Vyapar',
  },
  {
    path: ':salesReturnId/approval',
    canActivate: [permissionGuard(ReturnPermissions.approve)],
    loadComponent: () => import('./return-approval/return-approval.component').then((m) => m.ReturnApprovalComponent),
    title: 'Approve return | Vyapar',
  },
  {
    path: ':salesReturnId/refund',
    canActivate: [permissionGuard(ReturnPermissions.resolve)],
    loadComponent: () => import('./return-refund/return-refund.component').then((m) => m.ReturnRefundComponent),
    title: 'Refund | Vyapar',
  },
  {
    path: ':salesReturnId/replacement',
    canActivate: [permissionGuard(ReturnPermissions.resolve)],
    loadComponent: () => import('./return-replacement/return-replacement.component').then((m) => m.ReturnReplacementComponent),
    title: 'Replacement | Vyapar',
  },
  {
    path: ':salesReturnId',
    canActivate: [permissionGuard(ReturnPermissions.view)],
    loadComponent: () => import('./return-detail/return-detail.component').then((m) => m.ReturnDetailComponent),
    title: 'Sales return | Vyapar',
  },
];
