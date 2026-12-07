import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { dateProblem, PRICING_SOURCE_LABELS, quantityRange } from './customer-pricing.models';
import { CustomerPricingService } from './customer-pricing.service';

describe('customer pricing helpers', () => {
  it('describes quantity ranges', () => {
    expect(quantityRange(null, null)).toBe('any quantity');
    expect(quantityRange(10, null)).toBe('10+');
    expect(quantityRange(null, 9)).toBe('up to 9');
    expect(quantityRange(5, 20)).toBe('5–20');
  });

  it('validates effective dates like the API', () => {
    expect(dateProblem('2026-12-07', '', '2026-12-07')).toBeNull();
    expect(dateProblem('2026-12-06', '', '2026-12-07')).toContain('today or later');
    expect(dateProblem('2026-12-06', '', '2026-12-07', false)).toBeNull(); // unchanged start of an existing rule
    expect(dateProblem('2026-12-10', '2026-12-08', '2026-12-07')).toContain('on or after');
  });

  it('labels every pricing source', () => {
    expect(Object.keys(PRICING_SOURCE_LABELS)).toEqual(['TRANSACTION_OVERRIDE', 'CUSTOMER_SPECIFIC', 'CUSTOMER_TYPE', 'CUSTOMER_PRICE_LIST', 'SELECTED_PRICE_LIST', 'SHOP_DEFAULT_PRICE_LIST']);
  });
});

describe('CustomerPricingService', () => {
  let http: HttpTestingController;
  let service: CustomerPricingService;
  const api = environment.apiBaseUrl;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
    service = TestBed.inject(CustomerPricingService);
  });

  afterEach(() => http.verify());

  it('resolves a customer price with quantity and date', () => {
    service.resolve('c-1', [{ productSkuId: 's-1', quantity: 10 }], '2026-12-31').subscribe();
    const request = http.expectOne(`${api}/pricing/resolve-customer-price`);
    expect(request.request.body).toEqual({ customerId: 'c-1', lines: [{ productSkuId: 's-1', quantity: 10 }], pricingDate: '2026-12-31' });
    request.flush([]);
  });

  it('sends a reason when deactivating a special price', () => {
    service.setCustomerPriceActivation('r-1', false, 'Deal ended').subscribe();
    const request = http.expectOne(`${api}/customer-sku-prices/r-1/activation`);
    expect(request.request.body).toEqual({ isActive: false, reason: 'Deal ended' });
    request.flush({});
  });

  it('assigns a price list from a date', () => {
    service.assign('c-1', 'pl-1', '2026-12-10', null, 'Bulk buyer').subscribe();
    const request = http.expectOne(`${api}/customers/c-1/price-list-assignments`);
    expect(request.request.body).toEqual({ priceListId: 'pl-1', effectiveFrom: '2026-12-10', effectiveTo: null, reason: 'Bulk buyer' });
    request.flush({});
  });

  it('filters customer type rules by type', () => {
    service.typePrices('t-1').subscribe();
    const request = http.expectOne((r) => r.url === `${api}/customer-type-prices`);
    expect(request.request.params.get('customerTypeId')).toBe('t-1');
    request.flush([]);
  });
});
