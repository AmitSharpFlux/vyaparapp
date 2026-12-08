import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { ShopSelectorComponent } from '../../../features/shops/shop-selector/shop-selector.component';
import { CataloguePermissions } from '../../../features/categories/product-category.models';
import { CustomerPermissions } from '../../../features/customers/customer.models';
import { PricingPermissions } from '../../../features/pricing/pricing.models';
import { CustomerPricingPermissions } from '../../../features/customer-pricing/customer-pricing.models';
import { ShopPermissions } from '../../../features/shops/shop.models';
import { OrderPermissions } from '../../../features/orders/order.models';
import { BillingPermissions } from '../../../features/billing/billing.models';
import { ReturnPermissions } from '../../../features/returns/returns.models';

@Component({
  selector: 'app-application-shell',
  imports: [RouterLink, RouterLinkActive, RouterOutlet, ShopSelectorComponent],
  templateUrl: './application-shell.component.html',
  styleUrl: './application-shell.component.scss',
})
export class ApplicationShellComponent implements OnInit {
  private readonly auth = inject(AuthenticationService);
  private readonly router = inject(Router);

  protected readonly mobileNavigationOpen = signal(false);
  protected readonly canViewShops = computed(() => this.auth.hasPermission(ShopPermissions.view));
  protected readonly canViewCustomers = computed(() => this.auth.hasPermission(CustomerPermissions.view));
  protected readonly canViewOrders = computed(() => this.auth.hasPermission(OrderPermissions.view));
  protected readonly canViewInvoices = computed(() => this.auth.hasPermission(BillingPermissions.invoicesView));
  protected readonly canViewPayments = computed(() => this.auth.hasPermission(BillingPermissions.paymentsView));
  protected readonly canViewReturns = computed(() => this.auth.hasPermission(ReturnPermissions.view));
  protected readonly canViewProducts = computed(() => this.auth.hasPermission(CataloguePermissions.view));
  protected readonly canViewPricing = computed(() => this.auth.hasPermission(PricingPermissions.view));
  protected readonly canViewCustomerPricing = computed(() => this.auth.hasPermission(CustomerPricingPermissions.view));
  protected readonly activeShopId = computed(() => this.auth.activeShopId() ?? 'current');

  ngOnInit(): void {
    // The workspace needs a selected business; users without one are sent to registration or selection.
    if (!this.auth.activeTenantId()) {
      this.router.navigate([this.auth.session()?.tenants.length ? '/auth/select-tenant' : '/onboarding/shop']);
      return;
    }
    this.auth.ensurePermissions().subscribe({ error: () => undefined });
  }

  protected toggleMobileNavigation(): void {
    this.mobileNavigationOpen.update((isOpen) => !isOpen);
  }

  protected closeMobileNavigation(): void {
    this.mobileNavigationOpen.set(false);
  }
}
