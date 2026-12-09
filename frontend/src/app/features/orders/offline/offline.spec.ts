import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { environment } from '../../../../environments/environment';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { OfflineStoreService } from '../../../core/offline/offline-store.service';
import { ConnectivityService } from '../../../core/pwa/connectivity.service';
import { OrderFormComponent } from '../order-form/order-form.component';
import { OfflineCatalogueService } from './offline-catalogue.service';
import { OfflineDraftService } from './offline-draft.service';

const api = environment.apiBaseUrl;
const flush = () => new Promise((resolve) => setTimeout(resolve, 0));

/** Answers the next request matching `url` as soon as it is made (the services await each request in turn). */
async function answer(http: HttpTestingController, match: (url: string) => boolean, body: object | null, status = 200): Promise<{ body: unknown; method: string }> {
  for (let i = 0; i < 50; i++) {
    const pending = http.match((r) => match(r.urlWithParams));
    if (pending.length) {
      const request = pending[0];
      if (status === 0) request.error(new ProgressEvent('error'), { status: 0 });
      else if (status >= 400) request.flush(body, { status, statusText: 'Error' });
      else request.flush(body);
      return { body: request.request.body, method: request.request.method };
    }
    await flush();
  }
  throw new Error('No matching request was made.');
}

const sku = (id: string, name: string) => ({
  productSkuId: id, skuCode: id.toUpperCase(), barcode: null, displayName: name, isSellable: true, minOrderQuantity: 1,
  product: { productId: 'p', productCode: 'P', productName: name, isActive: true },
});
const customer = (id: string, name: string) => ({
  customerId: id, customerCode: id.toUpperCase(), customerName: name, mobileNumber: '+919811100001', whatsAppNumber: '+919811100001',
  companyName: 'Private Co', gstin: '27ABCDE1234F1Z5', city: 'Pune', customerType: { customerTypeId: 't', typeName: 'Retail' }, isActive: true,
  createdAt: '2026-12-01T00:00:00Z', updatedAt: '2026-12-01T00:00:00Z',
});

describe('Offline orders', () => {
  let http: HttpTestingController;
  const user = signal<string | null>('user-1');
  const permissions = new Set(['orders.create', 'orders.view', 'products.view', 'customers.view', 'pricing.view']);

  beforeEach(() => {
    user.set('user-1');
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(), provideHttpClientTesting(), provideRouter([]),
        {
          provide: AuthenticationService,
          useValue: {
            activeUserId: user, activeTenantId: signal('tenant-1'), activeShopId: signal('shop-1'),
            hasPermission: (code: string) => permissions.has(code), registerBeforeLogout: () => undefined,
          },
        },
      ],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('keeps each person’s offline data apart and removes it on sign-out', async () => {
    const store = TestBed.inject(OfflineStoreService);
    await store.set('note', 'first user');
    user.set('user-2');
    expect(await store.get('note')).toBeNull();
    await store.set('note', 'second user');
    user.set('user-1');
    expect(await store.get('note')).toBe('first user');
    await store.clearUser();
    expect(await store.get('note')).toBeNull();
    user.set('user-2');
    expect(await store.get('note')).toBe('second user');
    user.set(null);
    expect(await store.get('note')).toBeNull();
  });

  it('syncs a draft once, keeps it when offline and reports drafts the server refuses', async () => {
    const drafts = TestBed.inject(OfflineDraftService);
    const input = { customerId: 'c1', fulfillmentType: 'collection' as const, items: [{ productSkuId: 's1', quantity: 2 }] };
    const first = await drafts.save(input, 'Asha Traders', ['Rice 1 kg × 2']);
    const second = await drafts.save({ ...input, items: [{ productSkuId: 'gone', quantity: 1 }] }, 'Asha Traders', ['Old SKU × 1']);
    expect(drafts.pendingCount()).toBe(2);
    expect(first.input.clientDraftId).toBe(first.clientDraftId);
    await expect(drafts.save({ ...input, newCustomer: { customerName: 'X' } as never }, 'X', [])).rejects.toThrow();

    // Still offline: nothing is lost and nothing else is attempted.
    let run = drafts.sync();
    await answer(http, (u) => u === `${api}/orders`, null, 0);
    expect(await run).toBe(0);
    expect(drafts.pendingCount()).toBe(2);

    // Two sync calls at once share a single run (no duplicate requests).
    run = drafts.sync();
    const again = drafts.sync();
    expect(again).toBe(run);
    const posts: { body: unknown; method: string }[] = [];
    posts.push(await answer(http, (u) => u === `${api}/orders`, { orderId: 'o1', orderNumber: 'ORD-1' }));
    posts.push(await answer(http, (u) => u === `${api}/orders`, { detail: 'SKU gone is not sellable.' }, 422));
    expect(await run).toBe(1);
    expect(posts.every((p) => p.method === 'POST')).toBe(true);
    expect((posts.map((p) => (p.body as { clientDraftId: string }).clientDraftId)).sort()).toEqual([first.clientDraftId, second.clientDraftId].sort());

    const byId = new Map(drafts.drafts().map((d) => [d.clientDraftId, d]));
    const synced = [...byId.values()].find((d) => d.status === 'synced')!;
    const failed = [...byId.values()].find((d) => d.status === 'failed')!;
    expect(synced.orderNumber).toBe('ORD-1');
    expect(failed.error).toBe('SKU gone is not sellable.');
    expect(drafts.pendingCount()).toBe(0);

    // A synced or refused draft is never sent again.
    expect(await drafts.sync()).toBe(0);
    await drafts.discard(failed.clientDraftId);
    expect(drafts.drafts().length).toBe(1);
  });

  it('saves the catalogue without customers’ contact details and searches it offline', async () => {
    const catalogue = TestBed.inject(OfflineCatalogueService);
    const download = catalogue.download();
    await answer(http, (u) => u.startsWith(`${api}/product-skus`) && u.includes('page=1'), { items: [sku('s1', 'Basmati Rice 1 kg'), { ...sku('s2', 'Sugar'), isSellable: false }], totalCount: 2, page: 1, pageSize: 100 });
    await answer(http, (u) => u.startsWith(`${api}/customers`) && u.includes('page=1'), { items: [customer('c1', 'Asha Traders')], totalCount: 1, page: 1, pageSize: 100 });
    const info = await download;
    expect(info).toEqual(expect.objectContaining({ skus: 1, customers: 1 }));

    expect((await catalogue.searchSkus('basmati 1 kg')).map((s) => s.productSkuId)).toEqual(['s1']);
    expect(await catalogue.searchSkus('sugar')).toEqual([]);
    const [saved] = await catalogue.searchCustomers('asha');
    expect(saved.customerName).toBe('Asha Traders');
    expect(saved.mobileNumber).toBe('');
    expect(saved.gstin).toBeNull();
    expect(saved.companyName).toBeNull();
  });

  it('saves a new order offline as a draft from the existing order form', async () => {
    const catalogue = TestBed.inject(OfflineCatalogueService);
    const store = TestBed.inject(OfflineStoreService);
    await store.set('catalogue:skus', [sku('s1', 'Basmati Rice 1 kg')]);
    await store.set('catalogue:customers', [customer('c1', 'Asha Traders')]);
    await catalogue.refreshInfo();
    TestBed.inject(ConnectivityService).reportUnreachable();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);

    const fixture = TestBed.createComponent(OrderFormComponent);
    fixture.detectChanges();
    http.match(() => true).forEach((r) => r.error(new ProgressEvent('error'), { status: 0 })); // customer types
    const element = fixture.nativeElement as HTMLElement;
    expect(element.textContent).toContain('This order will be saved on this device');

    const component = fixture.componentInstance as unknown as {
      selectCustomer(c: unknown): void; selectSku(s: unknown): void; save(): void;
    };
    component.selectCustomer((await catalogue.searchCustomers('asha'))[0]);
    component.selectSku((await catalogue.searchSkus('rice'))[0]);
    fixture.detectChanges();
    expect(element.textContent).toContain('Save draft offline');
    component.save();
    for (let i = 0; i < 10; i++) await flush();

    const drafts = await TestBed.inject(OfflineDraftService).load();
    expect(drafts.length).toBe(1);
    expect(drafts[0].input.customerId).toBe('c1');
    expect(drafts[0].input.items).toEqual([expect.objectContaining({ productSkuId: 's1', quantity: 1 })]);
    expect(navigate).toHaveBeenCalledWith(['/orders/offline-drafts']);
    http.match(() => true).forEach((r) => r.error(new ProgressEvent('error'), { status: 0 }));
    TestBed.inject(ConnectivityService).reportReachable();
  });
});
