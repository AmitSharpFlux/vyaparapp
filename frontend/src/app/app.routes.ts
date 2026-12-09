import { Routes } from '@angular/router';
import { authenticationGuard } from './core/guards/authentication.guard';
import { OfflinePageComponent } from './features/offline/offline-page.component';
export const routes: Routes = [
  // Part of the main bundle (not lazy), so it can always be shown, even when other pages' code is not on the device.
  { path: 'offline', component: OfflinePageComponent, title: 'Offline | Vyapar' },
  {
    path: 'auth/login',
    loadComponent: () =>
      import('./features/auth/login/login.component').then((m) => m.LoginComponent),
  },
  {
    path: 'auth/register',
    loadComponent: () =>
      import('./features/auth/register/register.component').then((m) => m.RegisterComponent),
  },
  {
    path: 'auth/forgot-password',
    loadComponent: () =>
      import('./features/auth/forgot-password/forgot-password.component').then(
        (m) => m.ForgotPasswordComponent,
      ),
  },
  {
    path: 'auth/reset-password',
    loadComponent: () =>
      import('./features/auth/reset-password/reset-password.component').then(
        (m) => m.ResetPasswordComponent,
      ),
  },
  {
    path: 'auth/verify-email',
    loadComponent: () =>
      import('./features/auth/verify-email/verify-email.component').then((m) => m.VerifyEmailComponent),
  },
  {
    path: 'auth/select-tenant',
    canActivate: [authenticationGuard],
    loadComponent: () =>
      import('./features/auth/tenant-selection/tenant-selection.component').then(
        (m) => m.TenantSelectionComponent,
      ),
  },
  {
    path: 'auth/select-shop',
    canActivate: [authenticationGuard],
    loadComponent: () =>
      import('./features/auth/shop-selection/shop-selection.component').then(
        (m) => m.ShopSelectionComponent,
      ),
  },
  {
    path: 'onboarding/shop',
    canActivate: [authenticationGuard],
    loadComponent: () =>
      import('./features/shops/shop-registration/shop-registration.component').then(
        (m) => m.ShopRegistrationComponent,
      ),
    title: 'Register your shop | Vyapar',
  },
  {
    path: '',
    canActivate: [authenticationGuard],
    loadComponent: () =>
      import('./shared/layout/application-shell/application-shell.component').then(
        (m) => m.ApplicationShellComponent,
      ),
    children: [
      {
        path: 'products',
        loadChildren: () =>
          import('./features/products/products.routes').then((m) => m.productRoutes),
      },
      {
        path: 'categories',
        loadChildren: () =>
          import('./features/categories/categories.routes').then((m) => m.categoryRoutes),
      },
      {
        path: 'customers',
        loadChildren: () =>
          import('./features/customers/customers.routes').then((m) => m.customerRoutes),
      },
      {
        path: 'orders',
        loadChildren: () =>
          import('./features/orders/orders.routes').then((m) => m.orderRoutes),
      },
      {
        path: 'invoices',
        loadChildren: () => import('./features/billing/billing.routes').then((m) => m.billingRoutes),
      },
      {
        path: 'returns',
        loadChildren: () => import('./features/returns/returns.routes').then((m) => m.returnRoutes),
      },
      {
        path: 'inventory',
        loadChildren: () => import('./features/inventory/inventory.routes').then((m) => m.inventoryRoutes),
      },
      {
        path: 'reports',
        loadChildren: () => import('./features/reports/reports.routes').then((m) => m.reportRoutes),
      },
      {
        path: 'payments',
        loadChildren: () => import('./features/payments/payments.routes').then((m) => m.paymentRoutes),
      },
      {
        path: 'pricing',
        loadChildren: () => import('./features/pricing/pricing.routes').then((m) => m.pricingRoutes),
      },
      {
        path: 'customer-pricing',
        loadChildren: () =>
          import('./features/customer-pricing/customer-pricing.routes').then((m) => m.customerPricingRoutes),
      },
      {
        path: 'shops',
        loadChildren: () => import('./features/shops/shops.routes').then((m) => m.shopRoutes),
      },
      {
        path: 'staff',
        loadChildren: () => import('./features/staff/staff.routes').then((m) => m.staffRoutes),
      },
      {
        path: 'notifications',
        loadChildren: () => import('./features/notifications/notifications.routes').then((m) => m.notificationRoutes),
      },
      {
        path: 'background',
        loadChildren: () => import('./features/notifications/notifications.routes').then((m) => m.backgroundRoutes),
      },
      {
        path: 'settings',
        loadComponent: () => import('./features/settings/settings.component').then((m) => m.SettingsComponent),
        title: 'Settings | Vyapar',
      },
      {
        path: 'gst',
        loadChildren: () => import('./features/gst/gst.routes').then((m) => m.gstRoutes),
      },
      {
        path: '',
        loadChildren: () =>
          import('./features/dashboard/dashboard.routes').then((m) => m.dashboardRoutes),
      },
    ],
  },
  { path: '**', redirectTo: '' },
];
