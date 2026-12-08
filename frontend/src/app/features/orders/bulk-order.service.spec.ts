import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { BulkOrderService } from './bulk-order.service';

describe('BulkOrderService', () => {
  let service: BulkOrderService;
  let http: HttpTestingController;
  const base = `${environment.apiBaseUrl}/bulk-orders`;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(BulkOrderService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('uses the bulk-order routes for list, details, create and draft update', () => {
    service.search({ customer: 'Asha', page: 2 }).subscribe();
    const search = http.expectOne((request) => request.url === base);
    expect(search.request.params.get('customer')).toBe('Asha');
    expect(search.request.params.get('page')).toBe('2');
    search.flush({ items: [], page: 2, pageSize: 20, totalCount: 0, totalPages: 0 });

    const input = { fulfillmentType: 'collection' as const, items: [] };
    service.create(input).subscribe();
    http.expectOne(base).flush({});
    service.get('order-1').subscribe();
    http.expectOne(`${base}/order-1`).flush({});
    service.update('order-1', input).subscribe();
    http.expectOne((request) => request.url === `${base}/order-1` && request.method === 'PUT').flush({});
  });

  it('calls remaining, fulfillment scheduling, start, record and cancel endpoints', () => {
    const orderId = 'order-1';
    const fulfillmentId = 'fulfillment-1';
    service.remaining(orderId).subscribe();
    http.expectOne(`${base}/${orderId}/remaining`).flush([]);
    service.fulfillments(orderId).subscribe();
    http.expectOne(`${base}/${orderId}/fulfillments`).flush([]);

    const schedule = { fulfillmentType: 'collection' as const, items: [{ orderItemId: 'item-1', plannedQuantity: 3 }] };
    service.schedule(orderId, schedule).subscribe();
    const scheduleRequest = http.expectOne(`${base}/${orderId}/fulfillments`);
    expect(scheduleRequest.request.method).toBe('POST');
    expect(scheduleRequest.request.body).toEqual(schedule);
    scheduleRequest.flush({});

    service.start(orderId, fulfillmentId).subscribe();
    const start = http.expectOne(`${base}/${orderId}/fulfillments/${fulfillmentId}/start`);
    expect(start.request.method).toBe('POST');
    start.flush({});
    service.record(orderId, fulfillmentId, {
      fulfilledDate: '2026-12-07',
      items: [{ orderItemId: 'item-1', fulfilledQuantity: 2 }],
    }).subscribe();
    http.expectOne(`${base}/${orderId}/fulfillments/${fulfillmentId}/record`).flush({});
    service.cancelFulfillment(orderId, fulfillmentId, 'Customer rescheduled').subscribe();
    const cancel = http.expectOne(`${base}/${orderId}/fulfillments/${fulfillmentId}/cancel`);
    expect(cancel.request.body).toEqual({ reason: 'Customer rescheduled' });
    cancel.flush({});
  });

  it('requests, approves and rejects amendments through their resource routes', () => {
    const orderId = 'order-1';
    const amendmentId = 'amendment-1';
    service.amendments(orderId).subscribe();
    http.expectOne(`${base}/${orderId}/amendments`).flush([]);
    service.requestAmendment(orderId, 'Quantity change', [{ orderItemId: 'item-1', requestedQuantity: 12 }]).subscribe();
    const request = http.expectOne(`${base}/${orderId}/amendments`);
    expect(request.request.body).toEqual({
      reason: 'Quantity change',
      items: [{ orderItemId: 'item-1', requestedQuantity: 12 }],
    });
    request.flush({});
    service.approveAmendment(orderId, amendmentId, 'Approved').subscribe();
    http.expectOne(`${base}/${orderId}/amendments/${amendmentId}/approve`).flush({});
    service.rejectAmendment(orderId, amendmentId, 'Not available').subscribe();
    const reject = http.expectOne(`${base}/${orderId}/amendments/${amendmentId}/reject`);
    expect(reject.request.body).toEqual({ reason: 'Not available' });
    reject.flush({});
  });
});
