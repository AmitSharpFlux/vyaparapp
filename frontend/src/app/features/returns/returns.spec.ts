import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { environment } from '../../../environments/environment';
import { ReturnFormComponent } from './return-form/return-form.component';
import {
  estimateLineValue,
  quantityErrors,
  ReturnableLine,
  returnStatusBadge,
  returnStatusLabel,
  roundMoney,
} from './returns.models';
import { ReturnsService } from './returns.service';

const api = environment.apiBaseUrl;

const line = (id: string, invoiced: number, returnable: number, lineTotal: number): ReturnableLine => ({
  invoiceItemId: id, lineNumber: 1, productSkuId: `sku-${id}`, productName: `Product ${id}`, skuCode: `SKU-${id}`, unitName: 'pcs',
  hsnSacCode: null, invoicedQuantity: invoiced, returnedQuantity: invoiced - returnable, returnableQuantity: returnable,
  unitPrice: lineTotal / invoiced, gstRate: 18, lineTotal,
});

describe('returns helpers', () => {
  it('rounds money half away from zero to the paisa', () => {
    expect(roundMoney(1.005)).toBe(1.01);
    expect(roundMoney(-1.005)).toBe(-1.01);
    expect(roundMoney(0.1 + 0.2)).toBe(0.3);
  });

  it('estimates a line value pro rata to the invoice line total', () => {
    const l = line('a', 3, 3, 100);
    expect(estimateLineValue(l, 1)).toBe(33.33);
    expect(estimateLineValue(l, 3)).toBe(100);
    expect(estimateLineValue(l, 0)).toBe(0);
  });

  it('limits quantities to what is still returnable', () => {
    const lines = [line('a', 10, 4, 100), line('b', 2, 2, 50)];
    expect(quantityErrors(lines, { a: 4, b: 2 })).toEqual({});
    expect(quantityErrors(lines, { a: 5 })['a']).toContain('Only 4');
    expect(quantityErrors(lines, { b: -1 })['b']).toContain('positive');
    expect(quantityErrors(lines, { a: 1.00001 })['a']).toContain('4 decimal');
  });

  it('labels and colours statuses', () => {
    expect(returnStatusLabel('pending_approval')).toBe('Pending approval');
    expect(returnStatusBadge('pending_approval')).toContain('ui-badge-gold');
    expect(returnStatusBadge('rejected')).toContain('ui-badge-danger');
    expect(returnStatusBadge('completed')).toBe('ui-badge');
  });
});

describe('ReturnsService', () => {
  let http: HttpTestingController;
  let service: ReturnsService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
    service = TestBed.inject(ReturnsService);
  });

  afterEach(() => http.verify());

  it('uses the return workflow routes', () => {
    service.returnable('i').subscribe();
    http.expectOne(`${api}/invoices/i/returnable`).flush({});
    service.search({ status: 'pending_approval', customer: '', page: 1, pageSize: 20 }).subscribe();
    expect(http.expectOne((r) => r.url === `${api}/returns`).request.params.keys().sort()).toEqual(['page', 'pageSize', 'status']);
    service.approve('r', null, 'value_only').subscribe();
    expect(http.expectOne(`${api}/returns/r/approve`).request.body).toEqual({ remark: null, gstTreatment: 'value_only' });
    service.reject('r', 'Not our product').subscribe();
    expect(http.expectOne(`${api}/returns/r/reject`).request.body).toEqual({ reason: 'Not our product' });
    service.refund('r', { amount: 10, paymentMethodId: 'cash' }).subscribe();
    expect(http.expectOne(`${api}/returns/r/refunds`).request.method).toBe('POST');
    service.issueCredit('r', 25.5, null).subscribe();
    expect(http.expectOne(`${api}/returns/r/customer-credit`).request.body).toEqual({ amount: 25.5, remarks: null });
    service.replace('r', { items: [{ productSkuId: 's', quantity: 1 }], fulfillmentType: 'collection' }).subscribe();
    http.expectOne(`${api}/returns/r/replacements`).flush({});
    service.recordDisposition('r', { items: [{ salesReturnItemId: 'x', condition: 'damaged', quantity: 1 }] }).subscribe();
    http.expectOne(`${api}/returns/r/stock-dispositions`).flush({});
    service.complete('r').subscribe();
    http.expectOne(`${api}/returns/r/complete`).flush({});
    http.match(() => true).forEach((request) => request.flush({}));
  });

  it('fetches credit notes and the customer credit ledger', () => {
    service.creditNotePdf('cn', true).subscribe();
    const pdf = http.expectOne((r) => r.url === `${api}/credit-notes/cn/pdf`);
    expect(pdf.request.responseType).toBe('blob');
    pdf.flush(new Blob(['%PDF']));
    service.customerCredit('c', 2).subscribe();
    expect(http.expectOne((r) => r.url === `${api}/customers/c/store-credit`).request.params.get('page')).toBe('2');
    service.applyCredit('c', 'i', 40, null).subscribe();
    expect(http.expectOne(`${api}/customers/c/store-credit/apply`).request.body).toEqual({ invoiceId: 'i', amount: 40, remarks: null });
  });
});

describe('ReturnFormComponent', () => {
  let http: HttpTestingController;

  async function open() {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([
        { path: 'returns/new', component: ReturnFormComponent },
        { path: 'returns/:salesReturnId', children: [] },
      ])],
    });
    http = TestBed.inject(HttpTestingController);
    const harness = await RouterTestingHarness.create();
    const component = await harness.navigateByUrl('/returns/new?invoiceId=i-1', ReturnFormComponent);
    http.expectOne(`${api}/invoices/i-1/returnable`).flush({
      invoiceId: 'i-1', invoiceNumber: 'INV-1-26', invoiceDate: '2026-12-01', invoiceStatus: 'issued', customerId: 'c', customerName: 'Asha',
      orderId: 'o', orderNumber: 'ORD-1', grandTotal: 150, amountPaid: 0, lines: [line('a', 10, 4, 100), line('b', 2, 2, 50)],
    });
    harness.detectChanges();
    return { harness, component };
  }

  afterEach(() => http.verify());

  it('loads the invoice from the query string and blocks quantities above what is returnable', async () => {
    const { component } = await open();
    const [a] = component['lines']();
    component['setQuantity'](a, 5);
    expect(component['canSave']()).toBe(false);
    component['save'](true);
    http.expectNone(`${api}/returns`);
  });

  it('creates and submits only the selected lines', async () => {
    const { harness, component } = await open();
    const [a] = component['lines']();
    component['setQuantity'](a, 2);
    expect(component['total']()).toBe(20);
    component['save'](true);
    const request = http.expectOne(`${api}/returns`);
    expect(request.request.body).toEqual(expect.objectContaining({
      invoiceId: 'i-1', submit: true, items: [{ invoiceItemId: 'a', quantity: 2, condition: 'good' }],
    }));
    request.flush({ salesReturnId: 'r-1' });
    await harness.fixture.whenStable();
    expect(TestBed.inject(Router).url).toBe('/returns/r-1');
  });
});
