import { PagedResult } from '../customers/customer.models';

export type { PagedResult };

export const InventoryPermissions = {
  view: 'inventory.view',
  manage: 'inventory.manage',
  stockIn: 'inventory.stock_in',
  adjust: 'inventory.adjust',
  approve: 'inventory.adjustments.approve',
  transfer: 'inventory.transfer',
  valuation: 'inventory.valuation.view',
  shopSettings: 'shop_settings.manage',
} as const;

export type ValuationMethod = 'fifo' | 'weighted_average';
export type StockBucket = 'on_hand' | 'reserved' | 'damaged' | 'defective';
export type TransactionType =
  | 'opening_stock' | 'stock_in' | 'sales_out' | 'customer_return' | 'supplier_return' | 'stock_adjustment'
  | 'warehouse_transfer' | 'damage' | 'correction' | 'reservation' | 'reservation_release';
export type AdjustmentType = 'physical_count' | 'increase' | 'decrease' | 'mark_damaged' | 'mark_defective' | 'supplier_return';
export type AdjustmentStatus = 'pending_approval' | 'applied' | 'rejected' | 'cancelled';
export type TransferStatus = 'pending' | 'completed' | 'cancelled';

export interface InventorySettings {
  inventoryEnabled: boolean;
  allowNegativeStock: boolean;
  lowStockAlertsEnabled: boolean;
  reserveStockOnConfirmation: boolean;
  requireAdjustmentApproval: boolean;
  stockValuationMethod: ValuationMethod;
  defaultWarehouseId: string | null;
  defaultWarehouseName?: string | null;
}

export interface WarehouseInput {
  warehouseCode: string;
  warehouseName: string;
  addressLine1?: string | null;
  addressLine2?: string | null;
  city?: string | null;
  state?: string | null;
  postalCode?: string | null;
  contactName?: string | null;
  contactPhone?: string | null;
  contactEmail?: string | null;
}

export interface Warehouse extends WarehouseInput {
  warehouseId: string;
  isActive: boolean;
  isDefault: boolean;
  createdAt: string;
  updatedAt: string;
}

export interface StockLevel {
  inventoryStockId: string;
  productSkuId: string;
  productId: string;
  productName: string;
  skuCode: string;
  variantName: string | null;
  packagingName: string;
  unitName: string;
  warehouseId: string;
  warehouseCode: string;
  warehouseName: string;
  onHandQuantity: number;
  reservedQuantity: number;
  availableQuantity: number;
  damagedQuantity: number;
  defectiveQuantity: number;
  totalQuantity: number;
  minimumQuantity: number | null;
  isLowStock: boolean;
  updatedAt: string;
}

export interface SkuStock {
  productSkuId: string;
  productName: string;
  skuCode: string;
  unitName: string;
  onHandQuantity: number;
  reservedQuantity: number;
  availableQuantity: number;
  damagedQuantity: number;
  defectiveQuantity: number;
  totalQuantity: number;
  warehouses: StockLevel[];
}

export interface InventoryTransaction {
  inventoryTransactionId: string;
  sequenceNumber: number;
  productSkuId: string;
  productName: string | null;
  skuCode: string | null;
  warehouseId: string;
  warehouseName: string | null;
  transactionType: TransactionType;
  stockBucket: StockBucket;
  quantity: number;
  previousQuantity: number;
  updatedQuantity: number;
  unitCost: number | null;
  referenceType: string | null;
  referenceId: string | null;
  referenceNumber: string | null;
  orderId: string | null;
  salesReturnId: string | null;
  warehouseTransferId: string | null;
  inventoryAdjustmentId: string | null;
  transactionDate: string;
  remarks: string | null;
  createdByUserId: string;
  createdByName: string | null;
  createdAt: string;
}

export interface StockInInput {
  warehouseId: string;
  transactionType: 'stock_in' | 'opening_stock';
  transactionDate?: string | null;
  referenceNumber?: string | null;
  remarks?: string | null;
  items: { productSkuId: string; quantity: number; unitCost: number }[];
}

export interface StockInResult {
  referenceId: string;
  referenceNumber: string | null;
  transactions: InventoryTransaction[];
}

export interface AdjustmentInput {
  warehouseId: string;
  productSkuId: string;
  adjustmentType: AdjustmentType;
  stockBucket?: 'on_hand' | 'damaged' | 'defective' | null;
  quantity?: number | null;
  countedQuantity?: number | null;
  unitCost?: number | null;
  reason: string;
  remarks?: string | null;
}

export interface StockAdjustment {
  inventoryAdjustmentId: string;
  adjustmentNumber: string;
  warehouseId: string;
  warehouseName: string | null;
  productSkuId: string;
  productName: string | null;
  skuCode: string | null;
  adjustmentType: AdjustmentType;
  stockBucket: StockBucket;
  quantity: number | null;
  countedQuantity: number | null;
  systemQuantity: number;
  appliedQuantityChange: number | null;
  unitCost: number | null;
  reason: string;
  remarks: string | null;
  status: AdjustmentStatus;
  requiresApproval: boolean;
  requestedByUserId: string;
  requestedByName: string | null;
  requestedAt: string;
  decidedByUserId: string | null;
  decidedByName: string | null;
  decidedAt: string | null;
  decisionRemarks: string | null;
}

export interface TransferInput {
  sourceWarehouseId: string;
  destinationWarehouseId: string;
  transferDate?: string | null;
  notes?: string | null;
  completeNow: boolean;
  items: { productSkuId: string; quantity: number }[];
}

export interface WarehouseTransfer {
  warehouseTransferId: string;
  transferNumber: string;
  sourceWarehouseId: string;
  sourceWarehouseName: string | null;
  destinationWarehouseId: string;
  destinationWarehouseName: string | null;
  transferDate: string;
  status: TransferStatus;
  notes: string | null;
  createdByName: string | null;
  createdAt: string;
  completedByName: string | null;
  completedAt: string | null;
  cancelledByName: string | null;
  cancelledAt: string | null;
  cancellationReason: string | null;
  items: { warehouseTransferItemId: string; productSkuId: string; productName: string | null; skuCode: string | null; unitName: string | null; quantity: number }[];
}

export interface ValuationRow {
  productSkuId: string;
  productName: string | null;
  skuCode: string | null;
  warehouseId: string;
  warehouseName: string | null;
  quantity: number;
  fifoValue: number;
  weightedAverageValue: number;
  value: number;
  unitCost: number;
}

export interface Valuation {
  method: ValuationMethod;
  asOf: string;
  warehouseId: string | null;
  totalQuantity: number;
  totalValue: number;
  totalFifoValue: number;
  totalWeightedAverageValue: number;
  rows: ValuationRow[];
}

export interface InventoryDashboard {
  inventoryEnabled: boolean;
  activeWarehouses: number;
  stockedSkus: number;
  onHandQuantity: number;
  reservedQuantity: number;
  damagedQuantity: number;
  defectiveQuantity: number;
  lowStockCount: number;
  pendingAdjustments: number;
  pendingTransfers: number;
  lowStockItems: StockLevel[];
  recentTransactions: InventoryTransaction[];
}

export interface StockSearch {
  warehouseId?: string;
  productSkuId?: string;
  search?: string;
  lowStockOnly?: boolean;
  inStockOnly?: boolean;
  page: number;
  pageSize: number;
}

export interface TransactionSearch {
  warehouseId?: string;
  productSkuId?: string;
  transactionType?: TransactionType | '';
  orderId?: string;
  salesReturnId?: string;
  fromDate?: string;
  toDate?: string;
  page: number;
  pageSize: number;
}

export interface DocumentSearch {
  status?: string;
  warehouseId?: string;
  page: number;
  pageSize: number;
}

/** A SKU chosen in a form line. */
export interface SkuChoice {
  productSkuId: string;
  skuCode: string;
  productName: string;
  unitName: string;
}

// ---------- labels ----------

const TRANSACTION_LABELS: Record<TransactionType, string> = {
  opening_stock: 'Opening stock',
  stock_in: 'Stock in',
  sales_out: 'Sales out',
  customer_return: 'Customer return',
  supplier_return: 'Supplier return',
  stock_adjustment: 'Adjustment',
  warehouse_transfer: 'Transfer',
  damage: 'Damage',
  correction: 'Correction',
  reservation: 'Reserved',
  reservation_release: 'Reservation released',
};

export const TRANSACTION_TYPES = (Object.keys(TRANSACTION_LABELS) as TransactionType[]).map((value) => ({ value, label: TRANSACTION_LABELS[value] }));

export const ADJUSTMENT_TYPES: { value: AdjustmentType; label: string; hint: string }[] = [
  { value: 'physical_count', label: 'Physical count', hint: 'Set stock to the quantity counted on the shelf.' },
  { value: 'increase', label: 'Increase', hint: 'Add stock found or received outside a stock-in.' },
  { value: 'decrease', label: 'Decrease', hint: 'Remove stock that is lost, expired or written off.' },
  { value: 'mark_damaged', label: 'Mark damaged', hint: 'Move sellable stock to damaged.' },
  { value: 'mark_defective', label: 'Mark defective', hint: 'Move sellable stock to defective.' },
  { value: 'supplier_return', label: 'Return to supplier', hint: 'Send stock back to the supplier; it leaves the warehouse.' },
];

const BUCKET_LABELS: Record<StockBucket, string> = { on_hand: 'Sellable', reserved: 'Reserved', damaged: 'Damaged', defective: 'Defective' };

export function transactionTypeLabel(type: string): string {
  return TRANSACTION_LABELS[type as TransactionType] ?? type.replace(/_/g, ' ');
}

export function adjustmentTypeLabel(type: string): string {
  return ADJUSTMENT_TYPES.find((x) => x.value === type)?.label ?? type.replace(/_/g, ' ');
}

export function bucketLabel(bucket: string): string {
  return BUCKET_LABELS[bucket as StockBucket] ?? bucket;
}

export function statusLabel(status: string): string {
  const text = status.replace(/_/g, ' ');
  return text.charAt(0).toUpperCase() + text.slice(1);
}

export function statusBadge(status: string): string {
  switch (status) {
    case 'pending':
    case 'pending_approval':
      return 'ui-badge ui-badge-gold';
    case 'rejected':
    case 'cancelled':
      return 'ui-badge ui-badge-danger';
    default:
      return 'ui-badge';
  }
}

/** Signed quantity for history: "+5" / "−3". */
export function signed(quantity: number): string {
  const text = formatQuantity(Math.abs(quantity));
  return quantity > 0 ? `+${text}` : quantity < 0 ? `−${text}` : text;
}

export function formatQuantity(quantity: number): string {
  return Number(quantity.toFixed(4)).toString();
}

// ---------- form rules (mirrors the API) ----------

/** A positive quantity with at most 4 decimal places. */
export function validQuantity(value: number | null | undefined): boolean {
  return typeof value === 'number' && Number.isFinite(value) && value > 0 && Math.round(value * 10000) / 10000 === value;
}

/**
 * The change an adjustment would make to the chosen bucket today, or null when the input is incomplete.
 * Physical counts set the bucket to the counted quantity; everything else except increase removes stock.
 */
export function adjustmentChange(type: AdjustmentType, current: number, quantity: number | null, counted: number | null): number | null {
  if (type === 'physical_count') return counted === null || counted < 0 ? null : counted - current;
  if (!validQuantity(quantity)) return null;
  return type === 'increase' ? quantity! : -quantity!;
}

/** Whether the shop would hold this adjustment for approval (stock-reducing adjustments only). */
export function needsApproval(requireApproval: boolean, change: number | null, type: AdjustmentType): boolean {
  if (!requireApproval) return false;
  if (type === 'increase') return false;
  if (type === 'physical_count') return change !== null && change < 0;
  return true;
}

/** Errors for stock-in or transfer lines: a SKU and a valid quantity each, every SKU once. */
export function lineErrors(lines: { productSkuId: string | null; quantity: number | null; unitCost?: number | null }[]): string[] {
  const errors: string[] = [];
  if (!lines.length) errors.push('Add at least one SKU.');
  const seen = new Set<string>();
  lines.forEach((line, index) => {
    const n = index + 1;
    if (!line.productSkuId) errors.push(`Line ${n}: choose a SKU.`);
    else if (seen.has(line.productSkuId)) errors.push(`Line ${n}: this SKU is already listed.`);
    else seen.add(line.productSkuId);
    if (!validQuantity(line.quantity)) errors.push(`Line ${n}: enter a positive quantity with at most 4 decimal places.`);
    if (line.unitCost !== undefined && (line.unitCost === null || line.unitCost < 0)) errors.push(`Line ${n}: enter a unit cost of zero or more.`);
  });
  return errors;
}

/** Local date as yyyy-MM-dd. */
export function today(): string {
  const now = new Date();
  return new Date(now.getTime() - now.getTimezoneOffset() * 60000).toISOString().slice(0, 10);
}
