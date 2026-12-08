import { CreateOrderInput, Order, OrderListItem, OrderSearch } from './order.models';

export interface BulkOrderLineProgress {
  orderItemId: string;
  productSkuId: string;
  productName: string;
  skuCode: string;
  unit: string;
  orderedQuantity: number;
  fulfilledQuantity: number;
  remainingQuantity: number;
  reservedQuantity: number;
}

export interface OrderFulfillmentItem {
  orderFulfillmentItemId: string;
  orderItemId: string;
  productSkuId: string;
  productName: string;
  skuCode: string;
  unit: string;
  plannedQuantity: number;
  fulfilledQuantity: number;
  unitPrice: number;
}

export interface OrderFulfillment {
  orderFulfillmentId: string;
  orderId: string;
  fulfillmentNumber: number;
  scheduledDate: string | null;
  fulfilledDate: string | null;
  fulfillmentType: 'collection' | 'delivery';
  status: string;
  createdByUserId: string;
  handledByUserId: string | null;
  cancelledByUserId: string | null;
  notes: string | null;
  cancellationReason: string | null;
  createdAt: string;
  updatedAt: string;
  cancelledAt: string | null;
  items: OrderFulfillmentItem[];
}

export interface BulkOrderAmendmentItem {
  bulkOrderAmendmentItemId: string;
  orderItemId: string;
  previousQuantity: number;
  requestedQuantity: number | null;
  previousUnitPrice: number;
  requestedUnitPrice: number | null;
  previousSnapshot: unknown;
  approvedSnapshot: unknown;
}

export interface BulkOrderAmendment {
  bulkOrderAmendmentId: string;
  orderId: string;
  status: string;
  reason: string;
  requestedByUserId: string;
  requestedAt: string;
  reviewedByUserId: string | null;
  reviewedAt: string | null;
  reviewRemark: string | null;
  items: BulkOrderAmendmentItem[];
}

export interface BulkOrder {
  order: Order;
  fulfillmentProgressPercent: number;
  remainingClosed: boolean;
  items: BulkOrderLineProgress[];
  fulfillments: OrderFulfillment[];
  amendments: BulkOrderAmendment[];
}

export interface BulkOrderPage {
  items: OrderListItem[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface BulkOrderSearch extends OrderSearch {}

export type BulkOrderInput = CreateOrderInput & { expectedFulfillmentDate?: string | null };

export interface ScheduleFulfillmentInput {
  scheduledDate?: string | null;
  fulfillmentType: 'delivery' | 'collection';
  notes?: string | null;
  items: { orderItemId: string; plannedQuantity: number }[];
}

export interface RecordFulfillmentInput {
  fulfilledDate: string;
  notes?: string | null;
  items: { orderItemId: string; fulfilledQuantity: number }[];
}
