import { PagedResult } from '../customers/customer.models';

export const OrderPermissions = {
  view: 'orders.view',
  create: 'orders.create',
  update: 'orders.update',
  confirm: 'orders.confirm',
  cancel: 'orders.cancel',
  priceAdjustment: 'pricing.override',
} as const;

export type OrderStatus =
  | 'draft'
  | 'pending_confirmation'
  | 'confirmed'
  | 'processing'
  | 'ready_for_collection'
  | 'completed'
  | 'cancelled';

export interface OrderSearch {
  orderNumber?: string;
  customer?: string;
  status?: OrderStatus | '';
  paymentStatus?: 'unpaid' | 'partially_paid' | 'paid' | 'refunded' | '';
  fromDate?: string;
  toDate?: string;
  page?: number;
  pageSize?: number;
}

export interface OrderItemInput {
  productSkuId: string;
  quantity: number;
  discountPercent?: number | null;
  overrideUnitPrice?: number | null;
  adjustmentReason?: string | null;
}

export interface DeliveryAddressInput {
  addressLine1: string;
  addressLine2?: string | null;
  city: string;
  state: string;
  pinCode: string;
  contactName?: string | null;
  contactPhone?: string | null;
}

export interface CreateCustomerForOrder {
  customerName: string;
  mobileNumber: string;
  customerTypeId: string;
  billingAddressLine1: string;
  city: string;
  state: string;
  country: string;
  pinCode: string;
  confirmDuplicate: boolean;
}

export interface CreateOrderInput {
  customerId?: string | null;
  newCustomer?: CreateCustomerForOrder | null;
  fulfillmentType: 'delivery' | 'collection';
  placeOfSupplyState?: string | null;
  deliveryAddress?: DeliveryAddressInput | null;
  items: OrderItemInput[];
  note?: string | null;
}

export interface OrderItem {
  orderItemId: string;
  productId: string;
  productSkuId: string;
  productName: string;
  skuCode: string;
  variant: string | null;
  packaging: string | null;
  unit: string;
  quantity: number;
  baseUnitPrice: number;
  unitPrice: number;
  overrideUnitPrice: number | null;
  manualDiscountPercent: number;
  adjustmentReason: string | null;
  discountAmount: number;
  taxableAmount: number;
  gstRate: number;
  cgstAmount: number;
  sgstAmount: number;
  igstAmount: number;
  taxAmount: number;
  finalLineAmount: number;
  pricingSource: string | null;
  priceSnapshot: unknown;
  taxSnapshot: unknown;
  priceLockedAt: string | null;
}

export interface OrderStatusHistory {
  orderStatusHistoryId: string;
  previousStatus: OrderStatus | null;
  newStatus: OrderStatus;
  changedByUserId: string;
  remark: string | null;
  changedAt: string;
}

export interface OrderNote {
  orderNoteId: string;
  note: string;
  createdByUserId: string;
  createdAt: string;
}

export interface OrderAdjustment {
  orderPriceAdjustmentId: string;
  orderItemId: string | null;
  adjustmentType: 'manual_discount' | 'price_override';
  amount: number;
  reason: string;
  createdByUserId: string;
  createdAt: string;
}

export interface OrderListItem {
  orderId: string;
  orderNumber: string;
  customerId: string;
  customerName: string;
  status: OrderStatus;
  isBulkOrder: boolean;
  fulfillmentType: 'delivery' | 'collection';
  expectedFulfillmentDate: string | null;
  grandTotal: number;
  paymentStatus: string;
  createdAt: string;
}

export interface Order extends OrderListItem {
  placeOfSupplyState: string | null;
  deliveryAddress: DeliveryAddressInput | null;
  subtotal: number;
  discountAmount: number;
  taxableAmount: number;
  cgstAmount: number;
  sgstAmount: number;
  igstAmount: number;
  taxAmount: number;
  createdByUserId: string;
  confirmedByUserId: string | null;
  updatedAt: string;
  confirmedAt: string | null;
  pricesLockedAt: string | null;
  completedAt: string | null;
  cancelledAt: string | null;
  cancellationReason: string | null;
  items: OrderItem[];
  notes: OrderNote[];
  priceAdjustments: OrderAdjustment[];
  statusHistory: OrderStatusHistory[];
}

export type OrderPage = PagedResult<OrderListItem>;
