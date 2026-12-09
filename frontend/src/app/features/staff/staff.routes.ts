import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/guards/permission.guard';
import { StaffPermissions } from './staff.service';

export const staffRoutes: Routes = [
  {
    path: '',
    canActivate: [permissionGuard(StaffPermissions.manage)],
    loadComponent: () => import('./staff-list.component').then((m) => m.StaffListComponent),
    title: 'Staff | Vyapar',
  },
];
