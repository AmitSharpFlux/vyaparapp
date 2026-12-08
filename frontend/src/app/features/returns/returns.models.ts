import { PagedResult } from '../customers/customer.models';

/** Permission codes from the API's PermissionCodes; never role names. */
export const ReturnPermissions = {
  view: 'returns.view',
  create: 'returns.create',
  approve: 'returns.approve',
  resolve: 'returns.resolve',
  creditView: 'customer_credit.view',
  creditApply: 'customer_credit.apply',
  ordersCreate: 'orders.create',
} as const;

export type SalesReturnStatus = 'draft' | 'pending_approval' | 'approved' | 'rejected' | 'completed' | 'cancelled';
export type StockCondition = 'good' | 'damaged' | 'defective' | 'supplier_return';
export type GstTreatment = 'reverse_gst' | 'value_only';
export type ReturnAction =
  | 'update'
  | 'submit'
  | 'cancel'
  | 'approve'
  | 'reject'
  | 'issue_credit_note'
  | 'refund'
  | 'issue_credit'
  | 'replace'
  | 'record_disposition'
  | 'complete'
  | 'upload_attachment';

export const RETURN_STATUSES: readonly { value: SalesReturnStatus; label: string }[] = [
  { value: 'draft', label: 'Draft' },
  { value: 'pending_approval', label: 'Pending approval' },
  { value: 'approved', label: 'Approved' },
  { value: 'rejected', label: 'Rejected' },
  { value: 'completed', label: 'Completed' },
  { value: 'cancelled', label: 'Cancelled' },
];

export const RETURN_REASONS: readonly { value: string; label: string }[] = [
  { value: 'damaged', label: 'Damaged' },
  { value: 'defective', label: 'Defective' },
  { value: 'wrong_item', label: 'Wrong item' },
  { value: 'quality_issue', label: 'Quality issue' },
  { value: 'expired', label: 'Expired' },
  { value: 'excess_quantity', label: 'Excess quantity' },
  { value: 'customer_changed_mind', label: 'Customer changed mind' },
  { value: 'other', label: 'Other' },
];

export const STOCK_CONDITIONS: readonly { value: StockCondition; label: string; hint: string }[] = [
  { value: 'good', label: 'Good', hint: 'Resellable' },
  { value: 'damaged', label: 'Damaged', hint: 'Kept apart' },
  { value: 'defective', label: 'Defective', hint: 'Kept apart' },
  { value: 'supplier_return', label: 'Return to supplier', hint: 'Kept apart' },
];

export const CREDIT_TRANSACTION_LABELS: Record<string, string> = {
  credit_issued: 'Credit issued',
  credit_applied: 'Used on invoice',
  credit_restored: 'Credit restored',
};

export function returnStatusLabel(status: string): string {
  return RETURN_STATUSES.find((x) => x.value === status)?.label ?? status.replaceAll('_', ' ');
}

export function returnStatusBadge(status: string): string {
  switch (status) {
    case 'pending_approval':
      return 'ui-badge ui-badge-gold';
    case 'rejected':
      return 'ui-badge ui-badge-danger';
    case 'draft':
    case 'cancelled':
      return 'ui-badge ui-badge-muted';
    default:
      return 'ui-badge';
  }
}

export function reasonLabel(code: string): string {
  return RETURN_REASONS.find((x) => x.value === code)?.label ?? code.replaceAll('_', ' ');
}

export function conditionLabel(code: string): string {
  return STOCK_CONDITIONS.find((x) => x.value === code)?.label ?? code.replaceAll('_', ' ');
}

/** Rounds to 2 decimals the way the API does (half away from zero). */
export function roundMoney(value: number): number {
  return Math.sign(value) * Math.round((Math.abs(value) + Number.EPSILON) * 100) / 100;
}

/**
 * Estimate of a return line's value shown while the user types: the invoice line total pro rata to the quantity.
 * The API computes the authoritative amount per tax component from the invoice snapshot.
 */
export function estimateLineValue(line: ReturnableLine, quantity: number): number {
  if (!quantity || line.invoicedQuantity <= 0) return 0;
  return roundMoney((line.lineTotal * quantity) / line.invoicedQuantity);
}

/** Problems with requested return quantities, keyed by invoice line; empty when every quantity is valid. */
export function quantityErrors(lines: readonly ReturnableLine[], quantities: Record<string, number>): Record<string, string> {
  const errors: Record<string, string> = {};
  for (const line of lines) {
    const quantity = quantities[line.invoiceItemId] ?? 0;
    if (!quantity) continue;
    if (quantity < 0) errors[line.invoiceItemId] = 'Enter a positive quantity.';
    else if (Math.round(quantity * 10000) !== quantity * 10000) errors[line.invoiceItemId] = 'Use at most 4 decimal places.';
    else if (quantity > line.returnableQuantity) errors[line.invoiceItemId] = `Only ${line.returnableQuantity} can be returned.`;
  }
  return errors;
}

export interface ReturnableLine {
  invoiceItemId: string;
  lineNumber: number;
  productSkuId: string;
  productName: string;
  skuCode: string;
  unitName: string;
  hsnSacCode: string | null;
  invoicedQuantity: number;
  returnedQuantity: number;
  returnableQuantity: number;
  unitPrice: number;
  gstRate: number;
  lineTotal: number;
}

export interface ReturnableInvoice {
  invoiceId: string;
  invoiceNumber: string;
  invoiceDate: string;
  invoiceStatus: string;
  customerId: string;
  customerName: string;
  orderId: string;
  orderNumber: string;
  grandTotal: number;
  amountPaid: number;
  lines: ReturnableLine[];
}

export interface SalesReturnListItem {
  salesReturnId: string;
  returnNumber: string;
  status: SalesReturnStatus;
  returnDate: string;
  reasonCode: string;
  customerId: string;
  customerName: string;
  invoiceId: string;
  invoiceNumber: string;
  orderId: string;
  totalAmount: number;
  resolvedAmount: number;
  createdAt: string;
}

export interface SalesReturnPage extends PagedResult<SalesReturnListItem> {
  totalAmount: number;
}

export interface SalesReturnSearch {
  number?: string;
  customer?: string;
  customerId?: string;
  invoiceId?: string;
  status?: SalesReturnStatus | '';
  fromDate?: string;
  toDate?: string;
  page: number;
  pageSize: number;
}

export interface SalesReturnItem {
  salesReturnItemId: string;
  invoiceItemId: string;
  orderItemId: string;
  productId: string;
  productSkuId: string;
  productName: string;
  skuCode: string;
  unitName: string;
  hsnSacCode: string | null;
  invoicedQuantity: number;
  quantity: number;
  unitPrice: number;
  taxableAmount: number;
  gstRate: number;
  isTaxExempt: boolean;
  cgstAmount: number;
  sgstAmount: number;
  igstAmount: number;
  taxAmount: number;
  totalAmount: number;
  reportedCondition: StockCondition;
  remarks: string | null;
  disposedQuantity: number;
}

export interface SalesReturnHistory {
  salesReturnApprovalId: string;
  action: string;
  previousStatus: string | null;
  newStatus: string;
  remark: string | null;
  actedByUserId: string;
  actedByName: string | null;
  actedAt: string;
}

export interface SalesReturnAttachment {
  salesReturnAttachmentId: string;
  fileName: string;
  contentType: string;
  sizeBytes: number;
  uploadedByUserId: string;
  uploadedAt: string;
}

export interface SalesReturnResolution {
  salesReturnResolutionId: string;
  resolutionType: 'refund' | 'customer_credit' | 'replacement';
  amount: number;
  refundTransactionId: string | null;
  customerCreditTransactionId: string | null;
  replacementOrderId: string | null;
  remarks: string | null;
  createdByUserId: string;
  createdAt: string;
}

export interface StockDisposition {
  salesReturnStockDispositionId: string;
  salesReturnItemId: string;
  condition: StockCondition;
  quantity: number;
  restockable: boolean;
  stockBucket: string;
  location: string | null;
  notes: string | null;
  recordedByUserId: string;
  recordedAt: string;
}

export interface Refund {
  refundTransactionId: string;
  refundNumber: string;
  salesReturnId: string;
  creditNoteId: string;
  invoiceId: string;
  customerId: string;
  originalPaymentId: string | null;
  paymentMethodId: string;
  methodCode: string;
  methodName: string;
  amount: number;
  refundDate: string;
  referenceNumber: string | null;
  remarks: string | null;
  createdByUserId: string;
  createdAt: string;
}

export interface Replacement {
  replacementOrderId: string;
  salesReturnId: string;
  orderId: string;
  orderNumber: string;
  replacementValue: number;
  appliedReturnAmount: number;
  priceDifference: number;
  customerCreditTransactionId: string | null;
  remarks: string | null;
  createdByUserId: string;
  createdAt: string;
}

export interface CreditNoteSummary {
  creditNoteId: string;
  creditNoteNumber: string;
  creditNoteDate: string;
  gstTreatment: GstTreatment;
  taxableAmount: number;
  taxAmount: number;
  totalAmount: number;
}

export interface SalesReturn {
  salesReturnId: string;
  returnNumber: string;
  status: SalesReturnStatus;
  returnDate: string;
  reasonCode: string;
  remarks: string | null;
  gstTreatment: GstTreatment;
  customerId: string;
  customerName: string;
  invoiceId: string;
  invoiceNumber: string;
  invoiceDate: string;
  invoiceStatus: string;
  invoiceGrandTotal: number;
  invoiceAmountPaid: number;
  orderId: string;
  orderNumber: string;
  taxableAmount: number;
  cgstAmount: number;
  sgstAmount: number;
  igstAmount: number;
  taxAmount: number;
  totalAmount: number;
  resolvedAmount: number;
  unresolvedAmount: number;
  refundableAmount: number;
  inventoryStatus: string | null;
  dispositionComplete: boolean;
  createdByUserId: string;
  createdByName: string | null;
  createdAt: string;
  submittedAt: string | null;
  approvedByUserId: string | null;
  approvedByName: string | null;
  approvedAt: string | null;
  rejectedByUserId: string | null;
  rejectedAt: string | null;
  rejectionReason: string | null;
  completedByUserId: string | null;
  completedAt: string | null;
  cancelledAt: string | null;
  cancellationReason: string | null;
  items: SalesReturnItem[];
  history: SalesReturnHistory[];
  attachments: SalesReturnAttachment[];
  resolutions: SalesReturnResolution[];
  dispositions: StockDisposition[];
  creditNote: CreditNoteSummary | null;
  refunds: Refund[];
  replacements: Replacement[];
  allowedActions: ReturnAction[];
}

export interface ReturnItemInput {
  invoiceItemId: string;
  quantity: number;
  condition?: StockCondition;
  remarks?: string | null;
}

export interface CreateReturnInput {
  invoiceId: string;
  returnDate?: string | null;
  reasonCode: string;
  remarks?: string | null;
  items: ReturnItemInput[];
  submit: boolean;
}

export interface UpdateReturnInput {
  returnDate?: string | null;
  reasonCode: string;
  remarks?: string | null;
  items: ReturnItemInput[];
}

export interface RefundInput {
  amount: number;
  paymentMethodId: string;
  refundDate?: string | null;
  referenceNumber?: string | null;
  remarks?: string | null;
  originalPaymentId?: string | null;
}

export interface ReplacementInput {
  items: { productSkuId: string; quantity: number }[];
  fulfillmentType: 'collection' | 'delivery';
  expectedFulfillmentDate?: string | null;
  remarks?: string | null;
}

export interface DispositionInput {
  items: { salesReturnItemId: string; condition: StockCondition; quantity: number; location?: string | null; notes?: string | null }[];
}

export interface CreditNoteItem {
  creditNoteItemId: string;
  lineNumber: number;
  invoiceItemId: string;
  productName: string;
  skuCode: string;
  unitName: string;
  hsnSacCode: string | null;
  quantity: number;
  unitPrice: number;
  taxableAmount: number;
  gstRate: number;
  isTaxExempt: boolean;
  cgstAmount: number;
  sgstAmount: number;
  igstAmount: number;
  taxAmount: number;
  totalAmount: number;
}

export interface CreditNote {
  creditNoteId: string;
  creditNoteNumber: string;
  financialYear: string;
  creditNoteDate: string;
  salesReturnId: string;
  returnNumber: string;
  invoiceId: string;
  invoiceNumber: string;
  invoiceDate: string;
  customerId: string;
  reason: string;
  gstTreatment: GstTreatment;
  placeOfSupplyState: string | null;
  currencyCode: string;
  shop: { name?: string; gstin?: string | null };
  customer: { name?: string; gstin?: string | null };
  taxableAmount: number;
  cgstAmount: number;
  sgstAmount: number;
  igstAmount: number;
  taxAmount: number;
  totalAmount: number;
  amountInWords: string;
  createdByUserId: string;
  createdAt: string;
  items: CreditNoteItem[];
}

export interface CustomerCreditEntry {
  customerCreditTransactionId: string;
  entryNumber: number;
  transactionType: 'credit_issued' | 'credit_applied' | 'credit_restored';
  amount: number;
  balanceAfter: number;
  salesReturnId: string | null;
  creditNoteId: string | null;
  invoiceId: string | null;
  paymentId: string | null;
  replacementOrderId: string | null;
  remarks: string | null;
  createdByUserId: string;
  createdByName: string | null;
  createdAt: string;
}

export interface CustomerCredit {
  customerId: string;
  customerName: string;
  balance: number;
  totalIssued: number;
  totalApplied: number;
  entries: CustomerCreditEntry[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface ApplyCreditResult {
  paymentId: string;
  paymentNumber: string;
  invoiceId: string;
  invoiceNumber: string;
  amount: number;
  balanceAfter: number;
  invoiceOutstanding: number;
}
