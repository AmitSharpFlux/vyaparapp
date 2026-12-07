import { HttpErrorResponse, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { FormControl } from '@angular/forms';
import { environment } from '../../../environments/environment';
import { twoDecimalsValidator } from '../../shared/validation/form-validators';
import { CustomerService, fileNameFrom, possibleDuplicatesFrom } from './customer.service';

describe('CustomerService', () => {
  let service: CustomerService;
  let http: HttpTestingController;
  const base = `${environment.apiBaseUrl}/customers`;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(CustomerService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('sends only the filters that are set', () => {
    service.search({ search: 'asha', customerTypeId: undefined, isActive: null, scope: 'all', page: 2, pageSize: 20 }).subscribe();
    const request = http.expectOne((r) => r.url === base);
    expect(request.request.params.keys().sort()).toEqual(['page', 'pageSize', 'scope', 'search']);
    expect(request.request.params.get('search')).toBe('asha');
    request.flush({ items: [], page: 2, pageSize: 20, totalCount: 0, totalPages: 0 });
  });

  it('caches customer types', () => {
    service.types().subscribe();
    service.types().subscribe();
    http.expectOne(`${base}/types`).flush([]);
  });

  it('passes the commit flag and duplicate handling when importing', () => {
    const file = new File(['CustomerName'], 'customers.csv', { type: 'text/csv' });
    service.importCustomers(file, true, 'import').subscribe();
    const request = http.expectOne((r) => r.url === `${base}/import`);
    expect(request.request.method).toBe('POST');
    expect(request.request.params.get('commit')).toBe('true');
    expect(request.request.params.get('duplicateHandling')).toBe('import');
    expect((request.request.body as FormData).get('file')).toBeTruthy();
    request.flush({ committed: true, totalRows: 1, validRows: 1, importedCount: 1, skippedDuplicateCount: 0, errors: [], duplicates: [] });
  });

  it('exports with list filters but without paging, using the server file name', () => {
    let name = '';
    service.exportCustomers('csv', { scope: 'shop', page: 3, pageSize: 50, isActive: true }).subscribe((file) => (name = file.fileName));
    const request = http.expectOne((r) => r.url === `${base}/export`);
    expect(request.request.params.get('format')).toBe('csv');
    expect(request.request.params.has('page')).toBe(false);
    request.flush(new Blob(['x']), { headers: { 'Content-Disposition': 'attachment; filename=customers-20261205.csv' } });
    expect(name).toBe('customers-20261205.csv');
  });

  it('sends the customer being edited so it is not reported as its own duplicate', () => {
    service.checkDuplicates({ mobileNumber: '9876543210' }, 'c-1').subscribe();
    const request = http.expectOne(`${base}/duplicates/check`);
    expect(request.request.body).toEqual({ mobileNumber: '9876543210', excludeCustomerId: 'c-1' });
    request.flush([]);
  });
});

describe('customer helpers', () => {
  it('recognizes possible-duplicate conflicts only', () => {
    const match = { customerId: 'c-1', reasons: ['mobile_number'] };
    expect(possibleDuplicatesFrom(new HttpErrorResponse({ status: 409, error: { code: 'possible_duplicate', details: [match] } }))).toEqual([match]);
    expect(possibleDuplicatesFrom(new HttpErrorResponse({ status: 409, error: { code: 'other' } }))).toBeNull();
    expect(possibleDuplicatesFrom(new HttpErrorResponse({ status: 400 }))).toBeNull();
  });

  it('reads plain and encoded download file names', () => {
    expect(fileNameFrom('attachment; filename="a b.xlsx"')).toBe('a b.xlsx');
    expect(fileNameFrom("attachment; filename=x.csv; filename*=UTF-8''gr%C3%BCn.csv")).toBe('grün.csv');
    expect(fileNameFrom(null)).toBeNull();
  });

  it('limits money to two decimal places', () => {
    expect(twoDecimalsValidator(new FormControl(2500.5))).toBeNull();
    expect(twoDecimalsValidator(new FormControl('10.25'))).toBeNull();
    expect(twoDecimalsValidator(new FormControl(10.555))).toEqual({ decimals: true });
    expect(twoDecimalsValidator(new FormControl(''))).toBeNull();
  });
});
