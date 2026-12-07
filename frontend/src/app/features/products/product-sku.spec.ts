import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { formatQuantity, ProductSku, quantityProblems, SkuMatch } from './product-sku.models';
import { ProductSkuService } from './product-sku.service';
import { SkuPickerComponent } from './sku-picker/sku-picker.component';
import { UnitService } from './unit.service';

const unit = (symbol: string, allowsDecimal: boolean) =>
  ({ measurementUnitId: symbol, unitCode: symbol, unitName: symbol, symbol, unitCategory: 'weight', allowsDecimal }) as ProductSku['sellingUnit'];

const loose = { isLoose: true, allowsDecimalQuantity: true, quantityStep: 0.25, minOrderQuantity: 0.5, maxOrderQuantity: null, sellingUnit: unit('kg', true), packagingName: 'Loose (kg)' };
const bag = { isLoose: false, allowsDecimalQuantity: false, quantityStep: 1, minOrderQuantity: 2, maxOrderQuantity: 10, sellingUnit: unit('bag', false), packagingName: '25 kg bag' };

const sku = (id: string, name: string) => ({ productSkuId: id, skuCode: id.toUpperCase(), displayName: name, packagingName: '1 kg packet', packagingDescription: '1 pkt = 1 kg', isLoose: false, allowsDecimalQuantity: false, sellingUnit: unit('pkt', false) }) as ProductSku;

const match = (status: SkuMatch['status'], skus: ProductSku[]): SkuMatch => ({
  query: 'rice',
  status,
  requiresConfirmation: status !== 'exact',
  selectedSkuId: status === 'exact' ? skus[0].productSkuId : null,
  matchCount: skus.length,
  truncated: false,
  message: '',
  products: [{ product: { productId: 'p', productCode: 'RICE', productName: 'Rice', isActive: true }, variants: [{ variant: null, skus }] }],
});

describe('quantity rules', () => {
  it('allows decimal loose quantities in steps', () => {
    expect(quantityProblems(loose, 2.75)).toEqual([]);
    expect(quantityProblems(loose, 2.3)[0]).toContain('steps of 0.25');
    expect(quantityProblems(loose, 0.25)[0]).toContain('minimum');
  });

  it('requires whole packs within limits for fixed packaging', () => {
    expect(quantityProblems(bag, 4)).toEqual([]);
    expect(quantityProblems(bag, 2.5)[0]).toContain('whole packs');
    expect(quantityProblems(bag, 11)[0]).toContain('maximum');
    expect(quantityProblems(bag, 0)[0]).toContain('greater than zero');
  });

  it('formats quantities without trailing zeros', () => {
    expect(formatQuantity(25)).toBe('25');
    expect(formatQuantity(0.5)).toBe('0.5');
    expect(formatQuantity(1.2500000001)).toBe('1.25');
    expect(formatQuantity(null)).toBe('');
  });
});

describe('SKU and unit services', () => {
  let http: HttpTestingController;
  const api = environment.apiBaseUrl;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('looks up SKUs by exact code or barcode', () => {
    TestBed.inject(ProductSkuService).lookup('8901000000011').subscribe();
    const request = http.expectOne((r) => r.url === `${api}/product-skus/lookup`);
    expect(request.request.params.get('code')).toBe('8901000000011');
    request.flush({});
  });

  it('creates several SKUs in one all-or-nothing request', () => {
    const items = [{ productVariantId: 'v', productPackagingOptionId: 'p', skuCode: null, barcode: null, minOrderQuantity: null, maxOrderQuantity: null }];
    TestBed.inject(ProductSkuService).createMany('prod', items).subscribe();
    const request = http.expectOne(`${api}/products/prod/skus/bulk`);
    expect(request.request.body).toEqual({ items });
    request.flush([]);
  });

  it('converts between units through the API', () => {
    TestBed.inject(UnitService).convert(2.5, 'q', 'g').subscribe();
    const request = http.expectOne((r) => r.url === `${api}/unit-conversions/convert`);
    expect(request.request.params.get('quantity')).toBe('2.5');
    request.flush({});
  });
});

describe('SkuPickerComponent', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    vi.useFakeTimers();
    TestBed.configureTestingModule({ imports: [SkuPickerComponent], providers: [provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    vi.useRealTimers();
    http.verify();
  });

  function search(text: string) {
    const fixture = TestBed.createComponent(SkuPickerComponent);
    const selected: ProductSku[] = [];
    fixture.componentInstance.selected.subscribe((s) => selected.push(s));
    fixture.detectChanges();
    const input = fixture.nativeElement.querySelector('input') as HTMLInputElement;
    input.value = text;
    input.dispatchEvent(new Event('input'));
    vi.advanceTimersByTime(350);
    return { fixture, selected, request: http.expectOne((r) => r.url.endsWith('/product-skus/match')) };
  }

  it('never selects when several items match; the user must choose and confirm', () => {
    const { fixture, selected, request } = search('rice');
    request.flush(match('ambiguous', [sku('basmati', 'Rice · Basmati'), sku('kolam', 'Rice · Kolam')]));
    fixture.detectChanges();
    expect(selected).toEqual([]);
    const options = fixture.nativeElement.querySelectorAll('button.candidate') as NodeListOf<HTMLButtonElement>;
    expect(options.length).toBe(2);

    options[1].click();
    fixture.detectChanges();
    expect(selected).toEqual([]); // choosing is not enough
    const confirm = [...fixture.nativeElement.querySelectorAll('button')].find((b: HTMLButtonElement) => b.textContent?.includes('Confirm')) as HTMLButtonElement;
    confirm.click();
    expect(selected.map((s) => s.productSkuId)).toEqual(['kolam']);
  });

  it('still asks for confirmation when one item matches by name', () => {
    const { fixture, selected, request } = search('basmati 5kg');
    request.flush(match('single', [sku('basmati5', 'Rice · Basmati · 5 kg bag')]));
    fixture.detectChanges();
    expect(selected).toEqual([]);
  });

  it('selects directly only for an exact code or barcode', () => {
    const { selected, request } = search('RICE-KOL-1KG');
    request.flush(match('exact', [sku('kolam', 'Rice · Kolam')]));
    expect(selected.map((s) => s.productSkuId)).toEqual(['kolam']);
  });
});
