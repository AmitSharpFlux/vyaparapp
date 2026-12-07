export const PricingPermissions = {
  view: 'pricing.view',
  manage: 'pricing.manage',
  history: 'pricing.history.view',
  bulk: 'pricing.bulk_update',
  import: 'pricing.import',
  export: 'pricing.export',
} as const;

export type PriceListType = 'retail' | 'wholesale' | 'distributor' | 'special';

export const PRICE_LIST_TYPES: { value: PriceListType; label: string }[] = [
  { value: 'retail', label: 'Retail' },
  { value: 'wholesale', label: 'Wholesale' },
  { value: 'distributor', label: 'Distributor' },
  { value: 'special', label: 'Special' },
];

export interface PriceList {
  priceListId: string;
  shopId: string;
  priceListCode: string;
  priceListName: string;
  description: string | null;
  priceListType: PriceListType;
  currencyCode: string;
  effectiveFrom: string;
  effectiveTo: string | null;
  isDefault: boolean;
  isActive: boolean;
  isEffectiveToday: boolean;
  pricedSkuCount: number;
  createdAt: string;
  updatedAt: string;
}

export interface PriceListInput {
  priceListName: string;
  priceListCode: string | null;
  description: string | null;
  priceListType: PriceListType;
  currencyCode: string | null;
  effectiveFrom: string | null;
  effectiveTo: string | null;
  isDefault?: boolean;
}

export interface SkuSummary {
  productSkuId: string;
  skuCode: string;
  productName: string;
  variantName: string | null;
  packagingName: string;
  sellingUnitSymbol: string;
  isActive: boolean;
}

export interface PriceItem {
  priceListItemId: string;
  sellingPrice: number;
  minSellingQuantity: number | null;
  effectiveFrom: string;
  effectiveTo: string | null;
}

export interface SkuPriceRow {
  sku: SkuSummary;
  currentPrice: PriceItem | null;
  scheduledPrices: PriceItem[];
}

export interface SkuPricesPage {
  priceListId: string;
  currencyCode: string;
  asOf: string;
  items: SkuPriceRow[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export type BulkMode = 'percentage' | 'fixed_amount' | 'set';

export interface BulkRequest {
  mode: BulkMode;
  value?: number | null;
  roundTo?: number | null;
  categoryId?: string | null;
  productId?: string | null;
  productSkuIds?: string[] | null;
  items?: { productSkuId: string; sellingPrice: number; minSellingQuantity: number | null }[] | null;
  effectiveFrom?: string | null;
  reason: string;
  previewToken?: string | null;
}

export interface BulkChange {
  sku: SkuSummary;
  oldPrice: number | null;
  newPrice: number;
  difference: number | null;
  percentChange: number | null;
}

export interface BulkPreview {
  priceListId: string;
  currencyCode: string;
  effectiveFrom: string;
  changeCount: number;
  unchangedCount: number;
  skippedUnpricedCount: number;
  changes: BulkChange[];
  errors: { productSkuId: string | null; skuCode: string | null; message: string }[];
  previewToken: string;
}

export interface PriceImportResult {
  committed: boolean;
  totalRows: number;
  validRows: number;
  changeCount: number;
  unchangedCount: number;
  errors: { row: number; column: string | null; message: string }[];
  changes: BulkChange[];
  operationId: string | null;
}

export interface PriceHistoryEntry {
  skuPriceHistoryId: string;
  priceListId: string;
  priceListCode: string;
  priceListName: string;
  currencyCode: string;
  productSkuId: string;
  skuCode: string;
  changeType: 'set' | 'removed';
  changeSource: 'manual' | 'bulk' | 'import' | 'copy';
  previousPrice: number | null;
  newPrice: number | null;
  effectiveFrom: string;
  reason: string;
  changedByName: string | null;
  changedAt: string;
}

export type ResolutionStatus = 'priced' | 'missing_price' | 'no_price_list' | 'price_list_not_applicable' | 'sku_not_found' | 'sku_inactive';

export interface PriceResolution {
  status: ResolutionStatus;
  productSkuId: string;
  skuCode: string | null;
  priceListId: string | null;
  priceListCode: string | null;
  priceListItemId: string | null;
  sellingPrice: number | null;
  currencyCode: string | null;
  minSellingQuantity: number | null;
  effectiveFrom: string | null;
  effectiveTo: string | null;
  asOfDate: string;
  pricingSource: string | null;
  message: string;
}

/** Formats money in the list's currency, e.g. ₹1,250.00 (Indian digit grouping). */
export function formatMoney(amount: number | null | undefined, currency: string): string {
  if (amount === null || amount === undefined) return '—';
  try {
    return new Intl.NumberFormat('en-IN', { style: 'currency', currency, minimumFractionDigits: 2, maximumFractionDigits: 2 }).format(amount);
  } catch {
    return `${currency} ${amount.toFixed(2)}`;
  }
}

/** Price input: positive, at most 2 decimals. Returns a problem message or null. */
export function priceProblem(raw: string): string | null {
  const value = raw.trim();
  if (!value) return 'Enter a price.';
  if (!/^\d+(\.\d{1,2})?$/.test(value)) return value.startsWith('-') ? 'Prices cannot be negative.' : 'Use a number with up to 2 decimals.';
  if (Number(value) <= 0) return 'The price must be greater than zero.';
  return null;
}

export function todayIso(): string {
  const now = new Date();
  return new Date(now.getTime() - now.getTimezoneOffset() * 60000).toISOString().slice(0, 10);
}
