import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  BulkOrder,
  BulkOrderAmendment,
  BulkOrderInput,
  BulkOrderPage,
  BulkOrderSearch,
  OrderFulfillment,
  RecordFulfillmentInput,
  ScheduleFulfillmentInput,
} from './bulk-order.models';

@Injectable({ providedIn: 'root' })
export class BulkOrderService {
  private readonly http = inject(HttpClient);
  private readonly base = `${environment.apiBaseUrl}/bulk-orders`;

  search(criteria: BulkOrderSearch): Observable<BulkOrderPage> {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(criteria)) {
      if (value !== undefined && value !== null && value !== '') params = params.set(key, String(value));
    }
    return this.http.get<BulkOrderPage>(this.base, { params });
  }

  get(orderId: string): Observable<BulkOrder> {
    return this.http.get<BulkOrder>(`${this.base}/${orderId}`);
  }

  create(input: BulkOrderInput): Observable<BulkOrder> {
    return this.http.post<BulkOrder>(this.base, input);
  }

  update(orderId: string, input: BulkOrderInput): Observable<BulkOrder> {
    return this.http.put<BulkOrder>(`${this.base}/${orderId}`, input);
  }

  remaining(orderId: string): Observable<BulkOrder['items']> {
    return this.http.get<BulkOrder['items']>(`${this.base}/${orderId}/remaining`);
  }

  fulfillments(orderId: string): Observable<OrderFulfillment[]> {
    return this.http.get<OrderFulfillment[]>(`${this.base}/${orderId}/fulfillments`);
  }

  schedule(orderId: string, input: ScheduleFulfillmentInput): Observable<OrderFulfillment> {
    return this.http.post<OrderFulfillment>(`${this.base}/${orderId}/fulfillments`, input);
  }

  start(orderId: string, fulfillmentId: string): Observable<OrderFulfillment> {
    return this.http.post<OrderFulfillment>(`${this.base}/${orderId}/fulfillments/${fulfillmentId}/start`, null);
  }

  record(orderId: string, fulfillmentId: string, input: RecordFulfillmentInput): Observable<OrderFulfillment> {
    return this.http.post<OrderFulfillment>(`${this.base}/${orderId}/fulfillments/${fulfillmentId}/record`, input);
  }

  cancelFulfillment(orderId: string, fulfillmentId: string, reason: string): Observable<OrderFulfillment> {
    return this.http.post<OrderFulfillment>(`${this.base}/${orderId}/fulfillments/${fulfillmentId}/cancel`, { reason });
  }

  closeRemaining(orderId: string, reason: string): Observable<BulkOrder> {
    return this.http.post<BulkOrder>(`${this.base}/${orderId}/close-remaining`, { reason });
  }

  amendments(orderId: string): Observable<BulkOrderAmendment[]> {
    return this.http.get<BulkOrderAmendment[]>(`${this.base}/${orderId}/amendments`);
  }

  requestAmendment(
    orderId: string,
    reason: string,
    items: { orderItemId: string; requestedQuantity?: number | null; requestedUnitPrice?: number | null }[],
  ): Observable<BulkOrderAmendment> {
    return this.http.post<BulkOrderAmendment>(`${this.base}/${orderId}/amendments`, { reason, items });
  }

  approveAmendment(orderId: string, amendmentId: string, remark: string | null): Observable<BulkOrderAmendment> {
    return this.http.post<BulkOrderAmendment>(
      `${this.base}/${orderId}/amendments/${amendmentId}/approve`,
      { remark },
    );
  }

  rejectAmendment(orderId: string, amendmentId: string, reason: string): Observable<BulkOrderAmendment> {
    return this.http.post<BulkOrderAmendment>(
      `${this.base}/${orderId}/amendments/${amendmentId}/reject`,
      { reason },
    );
  }
}
