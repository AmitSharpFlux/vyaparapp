import { PagedResult } from '../customers/customer.models';

/** Permission codes from the API's PermissionCodes; never role names. */
export const BillingPermissions = {
  invoicesView: 'invoices.view',
  invoicesCreate: 'invoices.create',
  invoicesCancel: 'invoices.cancel',
  numberingManage: 'invoices.numbering.manage',
  paymentsView: 'payments.view',
  paymentsRecord: 'payments.record',
  paymentsReverse: 'payments.reverse',
  paymentMethodsManage: 'payment_methods.manage',
  pricingOverride: 'pricing.override',
} as const;

export type InvoicePaymentStatus = 'unpaid' | 'partially_paid' | 'paid' | 'overdue' | 'cancelled';
export type InvoiceStatus = 'issued' | 'cancelled';
export type InvoiceType = 'full_order' | 'fulfillment';

export const INVOICE_PAYMENT_STATUSES: readonly { value: InvoicePaymentStatus; label: string }[] = [
  { value: 'unpaid', label: 'Unpaid' },
  { value: 'partially_paid', label: 'Partially paid' },
  { value: 'paid', label: 'Paid' },
  { value: 'overdue', label: 'Overdue' },
  { value: 'cancelled', label: 'Cancelled' },
];

export function paymentStatusLabel(status: string): string {
  return INVOICE_PAYMENT_STATUSES.find((x) => x.value === status)?.label ?? status.replaceAll('_', ' ');
}

/** Badge modifier for a payment status: gold for money still due, muted for closed invoices. */
export function paymentStatusBadge(status: string): string {
  switch (status) {
    case 'overdue':
      return 'ui-badge ui-badge-danger';
    case 'unpaid':
    case 'partially_paid':
      return 'ui-badge ui-badge-gold';
    case 'cancelled':
      return 'ui-badge ui-badge-muted';
    default:
      return 'ui-badge';
  }
}

export interface InvoiceListItem {
  invoiceId: string;
  invoiceNumber: string;
  invoiceType: InvoiceType;
  status: InvoiceStatus;
  paymentStatus: InvoicePaymentStatus;
  invoiceDate: string;
  dueDate: string;
  daysOverdue: number;
  customerId: string;
  customerName: string;
  orderId: string;
  orderNumber: string;
  currencyCode: string;
  grandTotal: number;
  amountPaid: number;
  outstandingAmount: number;
}

export interface InvoiceTotals {
  count: number;
  grandTotal: number;
  amountPaid: number;
  outstandingAmount: number;
}

export interface InvoicePage extends PagedResult<InvoiceListItem> {
  totals: InvoiceTotals;
}

export interface AgeingBucket {
  bucket: 'current' | '1_30' | '31_60' | '61_90' | 'over_90';
  amount: number;
  count: number;
}

export const AGEING_LABELS: Record<AgeingBucket['bucket'], string> = {
  current: 'Not yet due',
  '1_30': '1–30 days overdue',
  '31_60': '31–60 days overdue',
  '61_90': '61–90 days overdue',
  over_90: 'Over 90 days overdue',
};

export interface OutstandingInvoicesPage extends InvoicePage {
  ageing: AgeingBucket[];
}

export interface InvoiceSearch {
  invoiceNumber?: string;
  customer?: string;
  customerId?: string;
  orderId?: string;
  fromDate?: string;
  toDate?: string;
  dueFrom?: string;
  dueTo?: string;
  paymentStatus?: InvoicePaymentStatus | '';
  page?: number;
  pageSize?: number;
}

export interface InvoiceItem {
  invoiceItemId: string;
  lineNumber: number;
  orderItemId: string;
  orderFulfillmentId: string | null;
  productId: string;
  productSkuId: string;
  productName: string;
  skuCode: string;
  variant: string | null;
  packaging: string | null;
  unit: string;
  hsnSacCode: string | null;
  quantity: number;
  baseUnitPrice: number;
  unitPrice: number;
  discountAmount: number;
  taxableAmount: number;
  gstRate: number;
  isTaxExempt: boolean;
  priceMode: string;
  cgstAmount: number;
  sgstAmount: number;
  igstAmount: number;
  taxAmount: number;
  finalLineAmount: number;
}

export interface InvoiceAdjustment {
  invoiceAdjustmentId: string;
  adjustmentType: 'discount' | 'charge' | 'round_off';
  description: string;
  amount: number;
}

export interface GstBreakdownLine {
  gstRate: number;
  hsnSacCode: string | null;
  taxableAmount: number;
  cgstAmount: number;
  sgstAmount: number;
  igstAmount: number;
  taxAmount: number;
}

export interface InvoicePaymentLine {
  paymentAllocationId: string;
  paymentId: string;
  paymentNumber: string;
  paymentDate: string;
  paymentMethod: string;
  referenceNumber: string | null;
  amount: number;
  isReversal: boolean;
  isReversed: boolean;
  reason: string | null;
  paymentStatus: string;
  createdAt: string;
}

export interface InvoiceHistoryEntry {
  invoiceStatusHistoryId: string;
  previousStatus: string | null;
  newStatus: string;
  previousPaymentStatus: string | null;
  newPaymentStatus: string;
  amountPaid: number;
  outstandingAmount: number;
  remark: string | null;
  changedByUserId: string;
  changedByName: string | null;
  changedAt: string;
}

/** Snapshot of a party as printed on the invoice (keys depend on seller/customer). */
export type PartySnapshot = Record<string, string | null | undefined>;

export interface Invoice {
  invoiceId: string;
  invoiceNumber: string;
  financialYear: string;
  invoiceType: InvoiceType;
  status: InvoiceStatus;
  paymentStatus: InvoicePaymentStatus;
  isOverdue: boolean;
  daysOverdue: number;
  invoiceDate: string;
  dueDate: string;
  paymentTermsDays: number;
  paymentTerms: string | null;
  orderId: string;
  orderNumber: string;
  customerId: string;
  customerName: string;
  currencyCode: string;
  placeOfSupplyState: string | null;
  seller: PartySnapshot;
  customer: PartySnapshot;
  deliveryAddress: PartySnapshot | null;
  subtotal: number;
  discountAmount: number;
  taxableAmount: number;
  cgstAmount: number;
  sgstAmount: number;
  igstAmount: number;
  taxAmount: number;
  adjustmentAmount: number;
  grandTotal: number;
  amountPaid: number;
  outstandingAmount: number;
  amountInWords: string;
  notes: string | null;
  termsAndConditions: string | null;
  footerText: string | null;
  paymentInstructions: string | null;
  createdByUserId: string;
  createdAt: string;
  cancelledByUserId: string | null;
  cancelledAt: string | null;
  cancellationReason: string | null;
  items: InvoiceItem[];
  adjustments: InvoiceAdjustment[];
  gstBreakdown: GstBreakdownLine[];
  payments: InvoicePaymentLine[];
  history: InvoiceHistoryEntry[];
}

export interface InvoiceableLine {
  orderItemId: string;
  orderFulfillmentId: string | null;
  fulfillmentNumber: number | null;
  fulfilledDate: string | null;
  productSkuId: string;
  productName: string;
  skuCode: string;
  unit: string;
  orderedQuantity: number;
  invoicedQuantity: number;
  quantity: number;
  unitPrice: number;
  discountAmount: number;
  taxableAmount: number;
  gstRate: number;
  taxAmount: number;
  finalLineAmount: number;
}

export interface InvoiceableOrder {
  orderId: string;
  orderNumber: string;
  isBulkOrder: boolean;
  orderStatus: string;
  customerId: string;
  customerName: string;
  canInvoice: boolean;
  blockedReason: string | null;
  blockedCode: string | null;
  defaultPaymentTermsDays: number;
  defaultTermsAndConditions: string | null;
  lines: InvoiceableLine[];
  taxableAmount: number;
  taxAmount: number;
  total: number;
  invoices: InvoiceListItem[];
}

export interface InvoiceAdjustmentInput {
  adjustmentType: 'discount' | 'charge';
  description: string;
  amount: number;
}

export interface GenerateInvoiceInput {
  invoiceDate?: string | null;
  paymentTermsDays?: number | null;
  paymentTerms?: string | null;
  notes?: string | null;
  termsAndConditions?: string | null;
  adjustments: InvoiceAdjustmentInput[];
  roundOff: boolean;
  /** Bulk orders only: fulfillments to bill; omit for every uninvoiced fulfilled quantity. */
  fulfillmentIds?: string[] | null;
}

// Payments

export interface PaymentMethod {
  paymentMethodId: string;
  methodCode: string;
  methodName: string;
  requiresReference: boolean;
  isSystem: boolean;
  isActive: boolean;
  sortOrder: number;
}

export interface PaymentMethodInput {
  methodCode?: string;
  methodName: string;
  requiresReference: boolean;
  isActive?: boolean;
  sortOrder: number;
}

export interface PaymentAllocation {
  paymentAllocationId: string;
  invoiceId: string;
  invoiceNumber: string;
  amount: number;
  reversesAllocationId: string | null;
  isReversed: boolean;
  reason: string | null;
  createdByUserId: string;
  createdAt: string;
}

export interface Payment {
  paymentId: string;
  paymentNumber: string;
  customerId: string;
  customerName: string;
  paymentMethodId: string;
  methodCode: string;
  methodName: string;
  currencyCode: string;
  amount: number;
  allocatedAmount: number;
  unallocatedAmount: number;
  paymentDate: string;
  referenceNumber: string | null;
  notes: string | null;
  isAdvance: boolean;
  status: 'recorded' | 'reversed';
  receivedByUserId: string;
  receivedByName: string | null;
  recordedByUserId: string;
  recordedAt: string;
  reversedByUserId: string | null;
  reversedAt: string | null;
  reversalReason: string | null;
  allocations: PaymentAllocation[];
}

export interface PaymentListItem {
  paymentId: string;
  paymentNumber: string;
  customerId: string;
  customerName: string;
  methodName: string;
  amount: number;
  allocatedAmount: number;
  unallocatedAmount: number;
  paymentDate: string;
  referenceNumber: string | null;
  status: 'recorded' | 'reversed';
  recordedAt: string;
}

export interface PaymentPage extends PagedResult<PaymentListItem> {
  totalAmount: number;
}

export interface PaymentSearch {
  customerId?: string;
  customer?: string;
  invoiceId?: string;
  paymentMethodId?: string;
  status?: 'recorded' | 'reversed' | '';
  fromDate?: string;
  toDate?: string;
  hasUnallocated?: boolean;
  page?: number;
  pageSize?: number;
}

export interface InvoicePaymentInput {
  paymentMethodId: string;
  amount: number;
  paymentDate?: string | null;
  referenceNumber?: string | null;
  notes?: string | null;
}

export interface RecordPaymentInput extends InvoicePaymentInput {
  customerId: string;
  allocations: { invoiceId: string; amount: number }[];
  allowAdvance: boolean;
}

export interface CustomerBalance {
  customerId: string;
  customerCode: string;
  customerName: string;
  mobileNumber: string;
  openInvoiceCount: number;
  totalInvoiced: number;
  totalPaid: number;
  outstanding: number;
  overdueAmount: number;
  advanceBalance: number;
  netBalance: number;
  oldestDueDate: string | null;
  /** Customer credit from sales returns, usable on invoices. */
  creditBalance: number;
}

export type CustomerBalancePage = PagedResult<CustomerBalance>;

export interface CustomerPaymentSummary {
  balance: CustomerBalance;
  openInvoices: InvoiceListItem[];
  ageing: AgeingBucket[];
  recentPayments: PaymentListItem[];
  advancePayments: PaymentListItem[];
}

// Numbering

export type SuffixMode = 'none' | 'fy_start_yy' | 'fy_end_yy' | 'fy_full' | 'custom';

export interface InvoiceNumberingAudit {
  invoiceNumberingAuditId: string;
  action: string;
  periodKey: string | null;
  previousValues: Record<string, unknown> | null;
  newValues: Record<string, unknown>;
  reason: string;
  changedByUserId: string;
  changedByName: string | null;
  changedAt: string;
}

export interface InvoiceNumbering {
  prefix: string;
  minimumDigits: number;
  suffixMode: SuffixMode;
  customSuffix: string | null;
  suffixSeparator: string;
  financialYearStartMonth: number;
  resetEveryFinancialYear: boolean;
  startingNumber: number;
  currentFinancialYear: string;
  currentPeriodKey: string;
  nextNumber: number;
  nextInvoiceNumber: string;
  lastIssuedNumber: number | null;
  updatedAt: string | null;
  audit: InvoiceNumberingAudit[];
}

export interface InvoiceNumberingInput {
  prefix: string;
  minimumDigits: number;
  suffixMode: SuffixMode;
  customSuffix: string | null;
  suffixSeparator: string;
  financialYearStartMonth: number;
  resetEveryFinancialYear: boolean;
  startingNumber: number;
  reason: string;
}

/**
 * Client-side preview of an invoice number. Mirrors the API's InvoiceNumberFormatter so the settings screen can
 * show the effect of a change before it is saved; the API remains the source of truth for issued numbers.
 */
export function previewInvoiceNumber(
  settings: Pick<InvoiceNumberingInput, 'prefix' | 'minimumDigits' | 'suffixMode' | 'customSuffix' | 'suffixSeparator' | 'financialYearStartMonth'>,
  date: Date,
  sequence: number,
): string {
  const startMonth = settings.financialYearStartMonth;
  const month = date.getMonth() + 1;
  const startYear = month >= startMonth ? date.getFullYear() : date.getFullYear() - 1;
  const two = (n: number) => String(n % 100).padStart(2, '0');
  let suffix = '';
  switch (settings.suffixMode) {
    case 'fy_start_yy':
      suffix = two(startYear);
      break;
    case 'fy_end_yy':
      suffix = two(startMonth === 1 ? startYear : startYear + 1);
      break;
    case 'fy_full':
      suffix = startMonth === 1 ? String(startYear) : `${startYear}-${two(startYear + 1)}`;
      break;
    case 'custom':
      suffix = (settings.customSuffix ?? '').trim().toUpperCase();
      break;
  }
  const number = String(sequence).padStart(Math.max(0, settings.minimumDigits), '0');
  const prefix = settings.prefix.trim().toUpperCase();
  return suffix ? `${prefix}${number}${settings.suffixSeparator}${suffix}` : `${prefix}${number}`;
}

/** Extracts the API's problem-details message (409/400) for display. */
export function apiErrorMessage(error: unknown, fallback: string): string {
  if (!error || typeof error !== 'object') return fallback;
  const body = (error as { error?: { detail?: string; title?: string; errors?: Record<string, string[]> } }).error;
  const firstFieldError = body?.errors ? Object.values(body.errors).flat()[0] : undefined;
  return firstFieldError ?? body?.detail ?? body?.title ?? fallback;
}

export function toQueryParams(criteria: object): Record<string, string> {
  const params: Record<string, string> = {};
  for (const [key, value] of Object.entries(criteria)) {
    if (value !== undefined && value !== null && value !== '') params[key] = String(value);
  }
  return params;
}
