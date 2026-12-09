import { StaffPermissions } from '../../../features/staff/staff.service';
import { NotificationBellComponent } from '../../../features/notifications/notification-bell.component';
import { NotificationPermissions, NotificationsService } from '../../../features/notifications/notifications.service';
import { Component, computed, DestroyRef, effect, HostListener, inject, OnInit, signal, untracked } from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { filter, from, of, switchMap } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { TranslatePipe } from '../../../core/i18n/translate.pipe';
import { translate } from '../../../core/i18n/translation.service';
import { UserPreferencesService } from '../../../core/i18n/user-preferences.service';
import { OfflineStoreService } from '../../../core/offline/offline-store.service';
import { ConnectivityService } from '../../../core/pwa/connectivity.service';
import { ToastService } from '../../../core/pwa/toast.service';
import { ShopSelectorComponent } from '../../../features/shops/shop-selector/shop-selector.component';
import { CataloguePermissions } from '../../../features/categories/product-category.models';
import { CustomerPermissions } from '../../../features/customers/customer.models';
import { PricingPermissions } from '../../../features/pricing/pricing.models';
import { CustomerPricingPermissions } from '../../../features/customer-pricing/customer-pricing.models';
import { ShopPermissions } from '../../../features/shops/shop.models';
import { OrderPermissions } from '../../../features/orders/order.models';
import { BillingPermissions } from '../../../features/billing/billing.models';
import { ReportPermissions } from '../../../features/reports/reports.models';
import { ReturnPermissions } from '../../../features/returns/returns.models';
import { InventoryPermissions } from '../../../features/inventory/inventory.models';
import { PushNotificationService } from '../../../features/notifications/push-notification.service';
import { OfflineCatalogueService } from '../../../features/orders/offline/offline-catalogue.service';
import { OfflineDraftService } from '../../../features/orders/offline/offline-draft.service';

@Component({
  selector: 'app-application-shell',
  imports: [RouterLink, RouterLinkActive, RouterOutlet, ShopSelectorComponent, NotificationBellComponent, TranslatePipe],
  templateUrl: './application-shell.component.html',
  styleUrl: './application-shell.component.scss',
})
export class ApplicationShellComponent implements OnInit {
  private readonly auth = inject(AuthenticationService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  private readonly preferences = inject(UserPreferencesService);
  private readonly push = inject(PushNotificationService);
  private readonly notifications = inject(NotificationsService);
  private readonly offlineCatalogue = inject(OfflineCatalogueService);
  private readonly offlineStore = inject(OfflineStoreService);
  private readonly toasts = inject(ToastService);
  protected readonly drafts = inject(OfflineDraftService);
  protected readonly connectivity = inject(ConnectivityService);

  protected readonly mobileNavigationOpen = signal(false);
  protected readonly accountMenuOpen = signal(false);
  protected readonly signingOut = signal(false);
  protected readonly canViewShops = computed(() => this.auth.hasPermission(ShopPermissions.view));
  protected readonly canManageStaff = computed(() => this.auth.hasPermission(StaffPermissions.manage));
  protected readonly canManageNotifications = computed(() => this.auth.hasPermission(NotificationPermissions.preferences));
  protected readonly canViewBackground = computed(() => this.auth.hasPermission(NotificationPermissions.backgroundView));
  protected readonly canViewCustomers = computed(() => this.auth.hasPermission(CustomerPermissions.view));
  protected readonly canViewOrders = computed(() => this.auth.hasPermission(OrderPermissions.view));
  protected readonly canCreateOrders = computed(() => this.auth.hasPermission(OrderPermissions.create));
  protected readonly canViewInvoices = computed(() => this.auth.hasPermission(BillingPermissions.invoicesView));
  protected readonly canViewPayments = computed(() => this.auth.hasPermission(BillingPermissions.paymentsView));
  protected readonly canViewReturns = computed(() => this.auth.hasPermission(ReturnPermissions.view));
  protected readonly canViewInventory = computed(() => this.auth.hasPermission(InventoryPermissions.view));
  protected readonly canViewReports = computed(() => this.auth.hasPermission(ReportPermissions.access));
  protected readonly canViewProducts = computed(() => this.auth.hasPermission(CataloguePermissions.view));
  protected readonly canViewPricing = computed(() => this.auth.hasPermission(PricingPermissions.view));
  protected readonly canViewCustomerPricing = computed(() => this.auth.hasPermission(CustomerPricingPermissions.view));
  protected readonly activeShopId = computed(() => this.auth.activeShopId() ?? 'current');
  protected readonly email = computed(() => this.auth.activeEmail());
  protected readonly initials = computed(() => {
    const name = (this.email() ?? '').split('@')[0].replace(/[^a-z0-9]/gi, '');
    return (name || 'V').slice(0, 2).toUpperCase();
  });

  constructor() {
    // Signing out: send what can still be sent, then remove this person's offline data from the device.
    this.auth.registerBeforeLogout(() =>
      from((async () => {
        if (this.connectivity.online()) await this.drafts.sync().catch(() => 0);
        await this.offlineStore.clearUser();
      })()),
    );

    // Coming back online: sync drafts saved offline and refresh the bell.
    effect(() => {
      const reconnects = this.connectivity.reconnected();
      if (reconnects === 0) return;
      untracked(() => void this.syncDrafts());
    });

    // A push received while the app is open: refresh the count and show it briefly.
    effect(() => {
      const message = this.push.incoming();
      if (!message) return;
      untracked(() => {
        this.notifications.refreshUnread().subscribe({ error: () => undefined });
        this.toasts.show(message.title, { detail: message.body, link: message.link, durationMs: 7000 });
      });
    });

    // Close the menus after navigating.
    this.router.events.pipe(filter((e) => e instanceof NavigationEnd), takeUntilDestroyed(this.destroyRef)).subscribe(() => {
      this.mobileNavigationOpen.set(false);
      this.accountMenuOpen.set(false);
    });
  }

  ngOnInit(): void {
    // The workspace needs a selected business; users without one are sent to registration or selection.
    if (!this.auth.activeTenantId()) {
      this.router.navigate([this.auth.session()?.tenants.length ? '/auth/select-tenant' : '/onboarding/shop']);
      return;
    }
    this.auth.ensurePermissions()
      .pipe(switchMap(() => this.connectivity.online() ? from(this.startOnline()) : of(null)), takeUntilDestroyed(this.destroyRef))
      .subscribe({ error: () => undefined });
    void this.drafts.load();
  }

  /** Work done once per visit while online; each step is optional and never blocks the screen. */
  private async startOnline(): Promise<void> {
    this.preferences.load().subscribe({ error: () => undefined });
    void this.push.init().catch(() => undefined);
    await this.syncDrafts();
    await this.offlineCatalogue.refreshIfStale().catch(() => undefined);
  }

  private async syncDrafts(): Promise<void> {
    const pending = (await this.drafts.load()).some((d) => d.status === 'pending');
    if (!pending) return;
    const count = await this.drafts.sync().catch(() => 0);
    if (count) this.toasts.show(translate('pwa.synced', { count }), { tone: 'success', link: '/orders/offline-drafts' });
  }

  protected toggleMobileNavigation(): void {
    this.mobileNavigationOpen.update((isOpen) => !isOpen);
  }

  protected closeMobileNavigation(): void {
    this.mobileNavigationOpen.set(false);
  }

  protected toggleAccountMenu(): void {
    this.accountMenuOpen.update((open) => !open);
  }

  @HostListener('document:keydown.escape')
  protected closeMenus(): void {
    this.accountMenuOpen.set(false);
    this.mobileNavigationOpen.set(false);
  }

  protected signOut(): void {
    if (this.signingOut()) return;
    this.signingOut.set(true);
    this.auth.logout().subscribe({
      next: () => void this.router.navigate(['/auth/login']),
      complete: () => this.signingOut.set(false),
    });
  }
}
