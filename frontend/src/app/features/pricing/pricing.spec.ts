import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { formatMoney, priceProblem } from './pricing.models';
import { PriceListService } from './price-list.service';
import { PricingService } from './pricing.service';

describe('pricing helpers', () => {
  it('shows the currency with Indian digit grouping', () => {
    expect(formatMoney(125000.5, 'INR')).toBe('₹1,25,000.50');
    expect(formatMoney(12.5, 'USD')).toContain('12.50');
    expect(formatMoney(null, 'INR')).toBe('—');
  });

  it('rejects negative, zero and over-precise prices', () => {
    expect(priceProblem('120.50')).toBeNull();
    expect(priceProblem('-5')).toContain('negative');
    expect(priceProblem('0')).toContain('greater than zero');
    expect(priceProblem('10.555')).toContain('2 decimals');
    expect(priceProblem('')).toContain('Enter');
  });
});

describe('price list and pricing services', () => {
  let http: HttpTestingController;
  const api = environment.apiBaseUrl;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('applies a bulk change with the token from its preview', () => {
    TestBed.inject(PriceListService).applyBulk('pl', { mode: 'percentage', value: 5, reason: 'r', previewToken: 'ABC' }).subscribe();
    const request = http.expectOne(`${api}/price-lists/pl/bulk-updates/apply`);
    expect(request.request.body.previewToken).toBe('ABC');
    request.flush({});
  });

  it('sends the reason only when committing an import', () => {
    const file = new File(['SkuCode,SellingPrice'], 'prices.csv', { type: 'text/csv' });
    TestBed.inject(PriceListService).importPrices('pl', file, true, 'Supplier list').subscribe();
    const request = http.expectOne((r) => r.url === `${api}/price-lists/pl/import`);
    expect(request.request.params.get('commit')).toBe('true');
    expect(request.request.params.get('reason')).toBe('Supplier list');
    request.flush({});
  });

  it('resolves prices for several SKUs at once', () => {
    TestBed.inject(PricingService).resolve(['a', 'b'], null, '2026-12-31').subscribe();
    const request = http.expectOne(`${api}/pricing/resolve`);
    expect(request.request.body).toEqual({ productSkuIds: ['a', 'b'], priceListId: null, asOfDate: '2026-12-31' });
    request.flush([]);
  });

  it('loads a SKU history page', () => {
    TestBed.inject(PricingService).history({ productSkuId: 'sku', page: 2 }).subscribe();
    const request = http.expectOne((r) => r.url === `${api}/pricing/history`);
    expect(request.request.params.get('productSkuId')).toBe('sku');
    expect(request.request.params.get('page')).toBe('2');
    request.flush({ items: [], page: 2, pageSize: 50, totalCount: 0, totalPages: 0 });
  });
});
