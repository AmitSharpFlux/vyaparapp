export const ReportPermissions = {
  dashboard: 'dashboard.access',
  access: 'reports.access',
  export: 'reports.export',
} as const;

export type ColumnType = 'text' | 'count' | 'quantity' | 'money' | 'date' | 'datetime' | 'status';
export type ExportFormat = 'csv' | 'xlsx' | 'pdf';

export interface ReportColumn {
  key: string;
  label: string;
  type: ColumnType;
  sortable: boolean;
  total: boolean;
}

export interface ReportChart {
  type: 'bar' | 'line' | 'pie';
  labelKey: string;
  valueKeys: string[];
}

export interface ReportDefinition {
  key: string;
  area: string;
  title: string;
  description: string;
  filters: string[];
  defaultRange: 'month' | 'all' | 'none';
  columns: ReportColumn[];
  defaultSort: string;
  defaultDescending: boolean;
  chart: ReportChart | null;
  note: string | null;
  canExport: boolean;
}

export interface ReportCatalogue {
  shopId: string;
  shopName: string;
  inventoryEnabled: boolean;
  areas: string[];
  reports: ReportDefinition[];
}

export type ReportCell = string | number | boolean | null;

export interface ReportTable {
  key: string;
  title: string;
  area: string;
  from: string | null;
  to: string | null;
  columns: ReportColumn[];
  rows: Record<string, ReportCell>[];
  totals: Record<string, ReportCell>;
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  sort: string;
  descending: boolean;
  chart: ReportChart | null;
  note: string | null;
}

export interface ReportExport {
  reportExportId: string;
  reportKey: string;
  reportTitle: string;
  format: ExportFormat;
  status: 'queued' | 'processing' | 'completed' | 'failed';
  requestedAt: string;
  startedAt: string | null;
  completedAt: string | null;
  rowCount: number | null;
  fileName: string | null;
  sizeBytes: number | null;
  error: string | null;
  shopId: string;
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

/** A finished file, or an export queued for the background worker. */
export type ExportResult = { kind: 'file'; blob: Blob; fileName: string } | { kind: 'queued'; export: ReportExport };

export interface ReportCriteria {
  preset?: string;
  from?: string;
  to?: string;
  customerId?: string;
  customerTypeId?: string;
  productId?: string;
  productSkuId?: string;
  categoryId?: string;
  warehouseId?: string;
  status?: string;
  groupBy?: string;
  segment?: string;
  bulkOnly?: boolean;
  sort?: string;
  descending?: boolean;
  page?: number;
  pageSize?: number;
}

// ---------- dashboard ----------

export interface DashboardPoint {
  key: string;
  label: string;
  value: number;
  count: number;
}

export interface DashboardData {
  from: string;
  to: string;
  sales: {
    totalSales: number;
    invoiceCount: number;
    grossAmount: number;
    discountAmount: number;
    taxableAmount: number;
    gstAmount: number;
    adjustmentAmount: number;
    returnsAmount: number;
    netSales: number;
    todaySales: number;
    monthSales: number;
  } | null;
  orders: {
    totalOrders: number;
    draft: number;
    pendingConfirmation: number;
    confirmed: number;
    processing: number;
    readyForCollection: number;
    completed: number;
    cancelled: number;
    orderValue: number;
    bulkOrders: number;
    pendingBulkQuantity: number;
    pendingFulfillments: number;
  } | null;
  invoices: {
    totalInvoices: number;
    paid: number;
    partiallyPaid: number;
    unpaid: number;
    overdue: number;
    cancelled: number;
    outstandingAmount: number;
    overdueAmount: number;
    openInvoices: number;
  } | null;
  payments: { received: number; paymentCount: number; creditApplied: number; byMethod: DashboardPoint[] } | null;
  customers: { totalCustomers: number; newCustomers: number; activeCustomers: number } | null;
  returns: { returns: number; returnValue: number; pendingApproval: number; refunded: number; creditIssued: number; creditNotes: number } | null;
  inventory: {
    lowStockCount: number;
    stockedSkus: number;
    availableQuantity: number;
    damagedQuantity: number;
    defectiveQuantity: number;
    lowStock: { productSkuId: string; skuCode: string; productName: string; warehouseName: string; available: number; minimum: number }[];
  } | null;
  approvals: { ordersPendingConfirmation: number; returnsPendingApproval: number; adjustmentsPendingApproval: number; bulkAmendmentsPending: number } | null;
  salesTrend: DashboardPoint[];
  salesTrendGrouping: 'day' | 'month';
  ordersByStatus: DashboardPoint[];
  topProducts: DashboardPoint[];
  recentOrders: { orderId: string; orderNumber: string; customerName: string; status: string; isBulkOrder: boolean; grandTotal: number; createdAt: string }[];
  recentPayments: { paymentId: string; paymentNumber: string; customerName: string; methodName: string; amount: number; paymentDate: string }[];
  generatedAt: string;
}

export interface DashboardResponse {
  shopId: string;
  shopName: string;
  preset: string;
  inventoryEnabled: boolean;
  canViewReports: boolean;
  data: DashboardData;
}

// ---------- labels and formatting ----------

export const datePresets: { value: string; label: string }[] = [
  { value: 'today', label: 'Today' },
  { value: 'yesterday', label: 'Yesterday' },
  { value: 'last_7_days', label: 'Last 7 days' },
  { value: 'last_30_days', label: 'Last 30 days' },
  { value: 'this_month', label: 'This month' },
  { value: 'previous_month', label: 'Previous month' },
  { value: 'custom', label: 'Custom range' },
];

export const areaLabels: Record<string, string> = {
  sales: 'Sales',
  orders: 'Orders',
  payments: 'Payments',
  customers: 'Customers',
  products: 'Products',
  inventory: 'Inventory',
  returns: 'Returns',
};

const orderStatuses = ['pending_confirmation', 'confirmed', 'processing', 'ready_for_collection', 'completed', 'cancelled', 'draft'];
const invoiceStatuses = ['open', 'paid', 'partially_paid', 'unpaid', 'overdue'];

/** Values a report's status filter accepts (the meaning of "status" differs per report). */
export const statusOptions: Record<string, string[]> = {
  'orders.list': orderStatuses,
  'orders.fulfillments': ['pending', 'scheduled', 'in_progress', 'partially_completed', 'completed', 'cancelled'],
  'payments.history': ['recorded', 'reversed'],
  'payments.invoices': invoiceStatuses,
  'customers.purchase_history': invoiceStatuses,
  'inventory.movements': ['opening_stock', 'stock_in', 'sales_out', 'customer_return', 'stock_adjustment', 'warehouse_transfer', 'damage', 'correction', 'reservation', 'reservation_release'],
  'inventory.adjustments': ['pending_approval', 'applied', 'rejected', 'cancelled'],
};

export function codeLabel(code: string | null | undefined): string {
  if (!code) return '—';
  const text = code.replace(/_/g, ' ');
  return text.charAt(0).toUpperCase() + text.slice(1);
}

const money = new Intl.NumberFormat('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const compactMoney = new Intl.NumberFormat('en-IN', { notation: 'compact', maximumFractionDigits: 1 });
const quantity = new Intl.NumberFormat('en-IN', { maximumFractionDigits: 4 });

export function formatMoney(value: number | null | undefined): string {
  return value === null || value === undefined ? '—' : '₹' + money.format(value);
}

export function formatCompactMoney(value: number): string {
  return '₹' + compactMoney.format(value);
}

export function formatQuantity(value: number | null | undefined): string {
  return value === null || value === undefined ? '—' : quantity.format(value);
}

export function formatDate(value: string): string {
  const [year, month, day] = value.slice(0, 10).split('-').map(Number);
  return new Date(year, month - 1, day).toLocaleDateString('en-IN', { day: '2-digit', month: 'short', year: 'numeric' });
}

export function formatCell(column: ReportColumn, value: ReportCell | undefined): string {
  if (value === null || value === undefined || value === '') return '—';
  switch (column.type) {
    case 'money':
      return formatMoney(Number(value));
    case 'quantity':
      return formatQuantity(Number(value));
    case 'count':
      return String(value);
    case 'date':
      return formatDate(String(value));
    case 'datetime':
      return new Date(String(value)).toLocaleString('en-IN', { dateStyle: 'medium', timeStyle: 'short' });
    case 'status':
      return codeLabel(String(value));
    default:
      return typeof value === 'boolean' ? (value ? 'Yes' : 'No') : String(value);
  }
}

export function isNumeric(column: ReportColumn): boolean {
  return column.type === 'money' || column.type === 'quantity' || column.type === 'count';
}

export function fileSize(bytes: number | null): string {
  if (bytes === null) return '—';
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}
