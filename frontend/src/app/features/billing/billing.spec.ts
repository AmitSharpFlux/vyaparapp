import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { FormControl } from '@angular/forms';
import { provideRouter, Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { environment } from '../../../environments/environment';
import { PaymentEntryComponent } from '../payments/payment-entry/payment-entry.component';
import { PaymentService } from '../payments/payment.service';
import { moneyValidator, sumMoney, todayIso } from '../payments/payment-validators';
import {
  apiErrorMessage,
  InvoiceListItem,
  paymentStatusBadge,
  paymentStatusLabel,
  previewInvoiceNumber,
  toQueryParams,
} from './billing.models';
import { InvoiceService } from './invoice.service';

const api = environment.apiBaseUrl;

describe('billing helpers', () => {
  const format = { prefix: 'inv-', minimumDigits: 0, suffixMode: 'fy_start_yy' as const, customSuffix: null, suffixSeparator: '-', financialYearStartMonth: 4 };

  it('previews invoice numbers exactly like the API formatter (INV-1000-26)', () => {
    const december = new Date(2026, 11, 7);
    expect(previewInvoiceNumber(format, december, 1000)).toBe('INV-1000-26');
    // January to March still belongs to the financial year that started the previous April.
    expect(previewInvoiceNumber(format, new Date(2027, 2, 31), 7)).toBe('INV-7-26');
    expect(previewInvoiceNumber(format, new Date(2027, 3, 1), 1)).toBe('INV-1-27');
    expect(previewInvoiceNumber({ ...format, suffixMode: 'fy_end_yy' }, december, 7)).toBe('INV-7-27');
    expect(previewInvoiceNumber({ ...format, suffixMode: 'fy_full', suffixSeparator: '/', minimumDigits: 5 }, december, 42)).toBe('INV-00042/2026-27');
    expect(previewInvoiceNumber({ ...format, suffixMode: 'fy_full', financialYearStartMonth: 1 }, december, 3)).toBe('INV-3-2026');
    expect(previewInvoiceNumber({ ...format, suffixMode: 'custom', customSuffix: 'a' }, december, 5)).toBe('INV-5-A');
    expect(previewInvoiceNumber({ ...format, suffixMode: 'none' }, december, 123456)).toBe('INV-123456');
  });

  it('labels payment statuses and highlights money that is due', () => {
    expect(paymentStatusLabel('partially_paid')).toBe('Partially paid');
    expect(paymentStatusLabel('overdue')).toBe('Overdue');
    expect(paymentStatusBadge('overdue')).toContain('ui-badge-danger');
    expect(paymentStatusBadge('unpaid')).toContain('ui-badge-gold');
    expect(paymentStatusBadge('cancelled')).toContain('ui-badge-muted');
    expect(paymentStatusBadge('paid')).toBe('ui-badge');
  });

  it('validates money to the paisa and sums without floating-point drift', () => {
    const check = (value: unknown) => moneyValidator(new FormControl(value));
    expect(check(10)).toBeNull();
    expect(check(10.25)).toBeNull();
    expect(check(0)).toEqual({ money: 'positive' });
    expect(check(-5)).toEqual({ money: 'positive' });
    expect(check(10.001)).toEqual({ money: 'precision' });
    expect(check('')).toBeNull();
    expect(sumMoney([0.1, 0.2])).toBe(0.3);
    expect(sumMoney([105, 210, -0.5])).toBe(314.5);
    expect(todayIso(new Date(2026, 0, 5))).toBe('2026-01-05');
  });

  it('shows the API problem detail, preferring field errors', () => {
    expect(apiErrorMessage({ error: { detail: 'Payment exceeds outstanding.' } }, 'x')).toBe('Payment exceeds outstanding.');
    expect(apiErrorMessage({ error: { title: 'Validation failed', errors: { Amount: ['Too much.'] } } }, 'x')).toBe('Too much.');
    expect(apiErrorMessage(null, 'fallback')).toBe('fallback');
    expect(toQueryParams({ a: 'x', b: '', c: undefined, d: 0, e: false })).toEqual({ a: 'x', d: '0', e: 'false' });
  });
});

describe('InvoiceService and PaymentService', () => {
  let http: HttpTestingController;
  let invoices: InvoiceService;
  let payments: PaymentService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
    invoices = TestBed.inject(InvoiceService);
    payments = TestBed.inject(PaymentService);
  });

  afterEach(() => http.verify());

  it('generates normal orders in full and bulk orders by fulfillment', () => {
    const input = { adjustments: [], roundOff: true, paymentTermsDays: 15, fulfillmentIds: ['f-1'] };
    invoices.generate('o-1', false, input).subscribe();
    const normal = http.expectOne(`${api}/orders/o-1/invoices`);
    expect(normal.request.method).toBe('POST');
    expect(normal.request.body).toEqual({ adjustments: [], roundOff: true, paymentTermsDays: 15 });
    normal.flush({});

    invoices.generate('o-2', true, input).subscribe();
    const bulk = http.expectOne(`${api}/bulk-orders/o-2/invoices`);
    expect(bulk.request.body.fulfillmentIds).toEqual(['f-1']);
    bulk.flush({});

    invoices.invoiceable('o-1').subscribe();
    http.expectOne(`${api}/orders/o-1/invoiceable`).flush({});
  });

  it('searches with only the filters that are set and fetches the PDF as a blob', () => {
    invoices.search({ invoiceNumber: 'INV-1', paymentStatus: 'overdue', customer: '', page: 1 }).subscribe();
    const search = http.expectOne((r) => r.url === `${api}/invoices`);
    expect(search.request.params.keys().sort()).toEqual(['invoiceNumber', 'page', 'paymentStatus']);
    search.flush({ items: [], page: 1, pageSize: 20, totalCount: 0, totalPages: 0, totals: { count: 0, grandTotal: 0, amountPaid: 0, outstandingAmount: 0 } });

    invoices.pdf('i-1', true).subscribe();
    const pdf = http.expectOne((r) => r.url === `${api}/invoices/i-1/pdf`);
    expect(pdf.request.responseType).toBe('blob');
    expect(pdf.request.params.get('inline')).toBe('true');
    pdf.flush(new Blob(['%PDF']));
  });

  it('calls cancel, invoice payment, numbering update and reset with reasons', () => {
    invoices.cancel('i-1', 'Wrong customer').subscribe();
    expect(http.expectOne(`${api}/invoices/i-1/cancel`).request.body).toEqual({ reason: 'Wrong customer' });
    invoices.recordPayment('i-1', { paymentMethodId: 'm', amount: 50 }).subscribe();
    expect(http.expectOne(`${api}/invoices/i-1/payments`).request.body).toEqual({ paymentMethodId: 'm', amount: 50 });
    invoices.resetSequence(1000, 'Old billing book').subscribe();
    expect(http.expectOne(`${api}/invoice-numbering/reset`).request.body).toEqual({ nextNumber: 1000, reason: 'Old billing book', financialYear: null });
    invoices.updateNumbering({ prefix: 'INV-', minimumDigits: 0, suffixMode: 'fy_start_yy', customSuffix: null, suffixSeparator: '-', financialYearStartMonth: 4, resetEveryFinancialYear: true, startingNumber: 1, reason: 'r' }).subscribe();
    expect(http.expectOne(`${api}/invoice-numbering`).request.method).toBe('PUT');
  });

  it('uses the payment, allocation, reversal and receivables routes', () => {
    payments.record({ customerId: 'c', paymentMethodId: 'm', amount: 10, allocations: [], allowAdvance: true }).subscribe();
    expect(http.expectOne(`${api}/payments`).request.body.allowAdvance).toBe(true);
    payments.allocate('p', 'i', 5).subscribe();
    expect(http.expectOne(`${api}/payments/p/allocations`).request.body).toEqual({ invoiceId: 'i', amount: 5 });
    payments.reverseAllocation('p', 'a', 'Wrong invoice').subscribe();
    expect(http.expectOne(`${api}/payments/p/allocations/a/reverse`).request.body).toEqual({ reason: 'Wrong invoice' });
    payments.reverse('p', 'Cheque bounced').subscribe();
    http.expectOne(`${api}/payments/p/reverse`).flush({});
    payments.methods(true).subscribe();
    expect(http.expectOne((r) => r.url === `${api}/payment-methods`).request.params.get('includeInactive')).toBe('true');
    payments.outstandingInvoices({ overdueOnly: true }).subscribe();
    expect(http.expectOne((r) => r.url === `${api}/receivables/outstanding-invoices`).request.params.get('overdueOnly')).toBe('true');
    payments.customerBalance('c').subscribe();
    http.expectOne(`${api}/customers/c/outstanding`).flush({});
    payments.customerSummary('c').subscribe();
    http.expectOne(`${api}/customers/c/payment-summary`).flush({});
    http.match(() => true).forEach((request) => request.flush({}));
  });
});

describe('PaymentEntryComponent', () => {
  let http: HttpTestingController;

  const invoice = (id: string, outstanding: number, daysOverdue = 0): InvoiceListItem => ({
    invoiceId: id, invoiceNumber: `INV-${id}-26`, invoiceType: 'full_order', status: 'issued', paymentStatus: daysOverdue ? 'overdue' : 'unpaid',
    invoiceDate: '2026-11-01', dueDate: '2026-11-15', daysOverdue, customerId: 'c-1', customerName: 'Asha Traders', orderId: 'o', orderNumber: 'ORD-1',
    currencyCode: 'INR', grandTotal: outstanding, amountPaid: 0, outstandingAmount: outstanding,
  });

  async function open(url: string) {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([
        { path: 'payments/new', component: PaymentEntryComponent },
        { path: 'payments/:paymentId', children: [] },
      ])],
    });
    http = TestBed.inject(HttpTestingController);
    const harness = await RouterTestingHarness.create();
    const component = await harness.navigateByUrl(url, PaymentEntryComponent);
    http.expectOne((r) => r.url === `${api}/payment-methods`).flush([
      { paymentMethodId: 'cash', methodCode: 'cash', methodName: 'Cash', requiresReference: false, isSystem: true, isActive: true, sortOrder: 10 },
      { paymentMethodId: 'upi', methodCode: 'upi', methodName: 'UPI', requiresReference: true, isSystem: true, isActive: true, sortOrder: 20 },
    ]);
    http.expectOne(`${api}/customers/c-1`).flush({ customerId: 'c-1', customerName: 'Asha Traders', customerCode: 'CUS-1' });
    http.expectOne((r) => r.url === `${api}/receivables/outstanding-invoices`).flush({
      items: [invoice('1', 105, 10), invoice('2', 210)], page: 1, pageSize: 100, totalCount: 2, totalPages: 1,
      totals: { count: 2, grandTotal: 315, amountPaid: 0, outstandingAmount: 315 }, ageing: [],
    });
    harness.detectChanges();
    return { harness, component, form: component['form'] };
  }

  afterEach(() => http.verify());

  it('preselects the invoice it was opened for', async () => {
    const { form } = await open('/payments/new?customerId=c-1&invoiceId=2');
    expect(form.controls.amount.value).toBe(210);
    expect(form.getRawValue().allocations).toEqual([0, 210]);
  });

  it('applies money oldest-due first and never beyond an invoice outstanding', async () => {
    const { component, form } = await open('/payments/new?customerId=c-1');
    form.controls.amount.setValue(150);
    component['autoAllocate']();
    expect(form.getRawValue().allocations).toEqual([105, 45]);
    form.controls.amount.setValue(400);
    component['autoAllocate']();
    expect(form.getRawValue().allocations).toEqual([105, 210]);
    expect(component['totals']().unallocated).toBe(85);
  });

  it('refuses to leave money unapplied unless it is kept as an explicit advance', async () => {
    const { harness, component, form } = await open('/payments/new?customerId=c-1');
    form.patchValue({ paymentMethodId: 'cash', amount: 400 });
    component['autoAllocate']();
    component['submit']();
    expect(component['error']()).toContain('85.00');
    http.expectNone(`${api}/payments`);

    form.controls.allowAdvance.setValue(true);
    component['submit']();
    const request = http.expectOne(`${api}/payments`);
    expect(request.request.body).toEqual(expect.objectContaining({
      customerId: 'c-1', paymentMethodId: 'cash', amount: 400, allowAdvance: true,
      allocations: [{ invoiceId: '1', amount: 105 }, { invoiceId: '2', amount: 210 }],
    }));
    request.flush({ paymentId: 'p-1' });
    await harness.fixture.whenStable();
    expect(TestBed.inject(Router).url).toBe('/payments/p-1');
  });

  it('requires a reference for methods such as UPI', async () => {
    const { component, form } = await open('/payments/new?customerId=c-1');
    form.patchValue({ paymentMethodId: 'upi', amount: 105 });
    component['autoAllocate']();
    component['submit']();
    expect(form.controls.referenceNumber.hasError('required')).toBe(true);
    http.expectNone(`${api}/payments`);
  });
});
