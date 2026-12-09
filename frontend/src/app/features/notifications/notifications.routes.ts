import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/guards/permission.guard';
import { NotificationPermissions } from './notifications.service';

export const notificationRoutes: Routes = [
  {
    path: '',
    loadComponent: () => import('./notification-list.component').then((m) => m.NotificationListComponent),
    title: 'Notifications | Vyapar',
  },
  {
    path: 'preferences',
    canActivate: [permissionGuard(NotificationPermissions.preferences)],
    loadComponent: () => import('./notification-preferences.component').then((m) => m.NotificationPreferencesComponent),
    title: 'Notification settings | Vyapar',
  },
  {
    path: 'announce',
    canActivate: [permissionGuard(NotificationPermissions.preferences)],
    loadComponent: () => import('./announcement-form.component').then((m) => m.AnnouncementFormComponent),
    title: 'Send announcement | Vyapar',
  },
  {
    path: ':notificationId',
    loadComponent: () => import('./notification-detail.component').then((m) => m.NotificationDetailComponent),
    title: 'Notification | Vyapar',
  },
];

export const backgroundRoutes: Routes = [
  {
    path: '',
    canActivate: [permissionGuard(NotificationPermissions.backgroundView)],
    loadComponent: () => import('./background-monitor.component').then((m) => m.BackgroundMonitorComponent),
    title: 'Background jobs | Vyapar',
  },
];
