import { inject, Injectable, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { OfflineStoreService } from '../../../core/offline/offline-store.service';
import { CustomerService } from '../../customers/customer.service';
import { CustomerListItem, CustomerPermissions } from '../../customers/customer.models';
import { CataloguePermissions } from '../../categories/product-category.models';
import { ProductSkuService } from '../../products/product-sku.service';
import { ProductSku } from '../../products/product-sku.models';
import { OrderPermissions } from '../order.models';

const PAGE_SIZE = 100;
const MAX_PAGES = 20; // at most 2,000 of each, enough for a shop's active catalogue
const SKUS = 'catalogue:skus';
const CUSTOMERS = 'catalogue:customers';

export interface OfflineCatalogueInfo {
  skus: number;
  customers: number;
  savedAt: string | null;
}

/**
 * A copy of the shop's sellable SKUs and active customers for preparing orders offline. Customers are reduced to what
 * order entry needs (name, code, city, type): contact numbers, GSTIN and addresses are not stored on the device.
 * Prices are not stored: the server prices every draft when it syncs. Refreshed when the app starts online (at most
 * every few hours) and from Settings; removed on sign-out.
 */
@Injectable({ providedIn: 'root' })
export class OfflineCatalogueService {
  private readonly store = inject(OfflineStoreService);
  private readonly auth = inject(AuthenticationService);
  private readonly skuService = inject(ProductSkuService);
  private readonly customerService = inject(CustomerService);

  readonly downloading = signal(false);
  readonly info = signal<OfflineCatalogueInfo>({ skus: 0, customers: 0, savedAt: null });

  /** Whether this person may prepare orders offline at all. */
  canUseOffline(): boolean {
    return this.auth.hasPermission(OrderPermissions.create) && this.auth.hasPermission(CataloguePermissions.view)
      && this.auth.hasPermission(CustomerPermissions.view);
  }

  async refreshInfo(): Promise<OfflineCatalogueInfo> {
    const skus = await this.store.getWithTime<ProductSku[]>(SKUS);
    const customers = await this.store.get<CustomerListItem[]>(CUSTOMERS);
    const info = { skus: skus?.value.length ?? 0, customers: customers?.length ?? 0, savedAt: skus?.updatedAt ?? null };
    this.info.set(info);
    return info;
  }

  /** Downloads when the saved copy is older than `maxAgeHours` (or missing). */
  async refreshIfStale(maxAgeHours = 6): Promise<void> {
    if (!this.canUseOffline()) return;
    const info = await this.refreshInfo();
    if (info.savedAt && Date.now() - Date.parse(info.savedAt) < maxAgeHours * 3_600_000) return;
    await this.download();
  }

  async download(): Promise<OfflineCatalogueInfo> {
    if (!this.canUseOffline()) return this.refreshInfo();
    this.downloading.set(true);
    try {
      const skus: ProductSku[] = [];
      for (let page = 1; page <= MAX_PAGES; page++) {
        const result = await firstValueFrom(this.skuService.search({ isActive: true, page, pageSize: PAGE_SIZE }));
        skus.push(...result.items.filter((s) => s.isSellable));
        if (page * PAGE_SIZE >= result.totalCount) break;
      }
      const customers: CustomerListItem[] = [];
      for (let page = 1; page <= MAX_PAGES; page++) {
        const result = await firstValueFrom(this.customerService.search({ scope: 'shop', isActive: true, page, pageSize: PAGE_SIZE }));
        customers.push(...result.items.map(minimalCustomer));
        if (page * PAGE_SIZE >= result.totalCount) break;
      }
      await this.store.set(SKUS, skus);
      await this.store.set(CUSTOMERS, customers);
      return await this.refreshInfo();
    } finally {
      this.downloading.set(false);
    }
  }

  async clear(): Promise<void> {
    await this.store.delete(SKUS);
    await this.store.delete(CUSTOMERS);
    await this.refreshInfo();
  }

  async searchSkus(term: string, limit = 20): Promise<ProductSku[]> {
    const words = normalize(term).split(' ').filter(Boolean);
    if (!words.length) return [];
    const skus = (await this.store.get<ProductSku[]>(SKUS)) ?? [];
    return skus.filter((s) => matches(`${s.displayName} ${s.skuCode} ${s.barcode ?? ''} ${s.product.productName}`, words)).slice(0, limit);
  }

  async searchCustomers(term: string, limit = 15): Promise<CustomerListItem[]> {
    const words = normalize(term).split(' ').filter(Boolean);
    const customers = (await this.store.get<CustomerListItem[]>(CUSTOMERS)) ?? [];
    return (words.length ? customers.filter((c) => matches(`${c.customerName} ${c.customerCode} ${c.city}`, words)) : customers).slice(0, limit);
  }

  async findSku(productSkuId: string): Promise<ProductSku | null> {
    return ((await this.store.get<ProductSku[]>(SKUS)) ?? []).find((s) => s.productSkuId === productSkuId) ?? null;
  }
}

/** Only what order entry shows; personal contact details stay on the server. */
function minimalCustomer(c: CustomerListItem): CustomerListItem {
  return {
    customerId: c.customerId, customerCode: c.customerCode, customerName: c.customerName, city: c.city,
    customerType: c.customerType, isActive: c.isActive, createdAt: c.createdAt, updatedAt: c.updatedAt,
    mobileNumber: '', whatsAppNumber: null, companyName: null, gstin: null,
  };
}

function normalize(value: string): string {
  return value.toLowerCase().replace(/\s+/g, ' ').trim();
}

function matches(haystack: string, words: string[]): boolean {
  const text = normalize(haystack);
  return words.every((w) => text.includes(w));
}
