import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  CreateOrderInput,
  Order,
  OrderItemInput,
  OrderPage,
  OrderSearch,
  OrderStatus,
  OrderStatusHistory,
} from './order.models';

@Injectable({ providedIn: 'root' })
export class OrderService {
  private readonly http = inject(HttpClient);
  private readonly base = `${environment.apiBaseUrl}/orders`;

  search(criteria: OrderSearch): Observable<OrderPage> {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(criteria)) {
      if (value !== undefined && value !== null && value !== '') params = params.set(key, String(value));
    }
    return this.http.get<OrderPage>(this.base, { params });
  }

  get(orderId: string): Observable<Order> {
    return this.http.get<Order>(`${this.base}/${orderId}`);
  }

  create(input: CreateOrderInput): Observable<Order> {
    return this.http.post<Order>(this.base, input);
  }

  update(orderId: string, input: Omit<CreateOrderInput, 'newCustomer'>): Observable<Order> {
    return this.http.put<Order>(`${this.base}/${orderId}`, input);
  }

  addItem(orderId: string, input: OrderItemInput): Observable<Order> {
    return this.http.post<Order>(`${this.base}/${orderId}/items`, input);
  }

  updateItem(orderId: string, itemId: string, input: OrderItemInput): Observable<Order> {
    return this.http.put<Order>(`${this.base}/${orderId}/items/${itemId}`, input);
  }

  removeItem(orderId: string, itemId: string): Observable<Order> {
    return this.http.delete<Order>(`${this.base}/${orderId}/items/${itemId}`);
  }

  submit(orderId: string, remark: string | null = null): Observable<Order> {
    return this.http.post<Order>(`${this.base}/${orderId}/submit`, { remark });
  }

  confirm(orderId: string, remark: string | null = null): Observable<Order> {
    return this.http.post<Order>(`${this.base}/${orderId}/confirm`, { remark });
  }

  reject(orderId: string, reason: string): Observable<Order> {
    return this.http.post<Order>(`${this.base}/${orderId}/reject`, { remark: reason });
  }

  cancel(orderId: string, reason: string): Observable<Order> {
    return this.http.post<Order>(`${this.base}/${orderId}/cancel`, { reason });
  }

  changeStatus(orderId: string, status: OrderStatus, remark: string | null = null): Observable<Order> {
    return this.http.put<Order>(`${this.base}/${orderId}/status/${status}`, { remark });
  }

  history(orderId: string): Observable<OrderStatusHistory[]> {
    return this.http.get<OrderStatusHistory[]>(`${this.base}/${orderId}/status-history`);
  }
}
