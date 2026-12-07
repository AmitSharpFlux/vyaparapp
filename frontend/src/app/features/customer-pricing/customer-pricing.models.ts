import { SkuSummary } from '../pricing/pricing.models';

export const CustomerPricingPermissions = {
  view: 'customer_pricing.view',
  manage: 'customer_pricing.manage',
  manageTypes: 'customer_type_pricing.manage',
  assign: 'customer_price_list.assign',
  history: 'customer_pricing.history.view',
  override: 'pricing.override',
} as const;

export type PricingSource = 'TRANSACTION_OVERRIDE' | 'CUSTOMER_SPECIFIC' | 'CUSTOMER_TYPE' | 'CUSTOMER_PRICE_LIST' | 'SELECTED_PRICE_LIST' | 'SHOP_DEFAULT_PRICE_LIST';

export const PRICING_SOURCE_LABELS: Record<PricingSource, string> = {
  TRANSACTION_OVERRIDE: 'One-time override',
  CUSTOMER_SPECIFIC: 'Customer special price',
  CUSTOMER_TYPE: 'Customer type rule',
  CUSTOMER_PRICE_LIST: "Customer's price list",
  SELECTED_PRICE_LIST: 'Selected price list',
  SHOP_DEFAULT_PRICE_LIST: 'Shop default price list',
};

export interface CustomerSkuPrice {
  customerSkuPriceId: string;
  customerId: string;
  sku: SkuSummary;
  sellingPrice: number;
  currencyCode: string;
  minQuantity: number | null;
  maxQuantity: number | null;
  effectiveFrom: string;
  effectiveTo: string | null;
  reason: string;
  isActive: boolean;
  isEffectiveToday: boolean;
  standardPrice: number | null;
  standardPriceListCode: string | null;
}

export interface CustomerPriceInput {
  productSkuId?: string;
  sellingPrice: number;
  minQuantity: number | null;
  maxQuantity: number | null;
  effectiveFrom: string | null;
  effectiveTo: string | null;
  reason: string;
}

export type TypeRuleType = 'fixed_price' | 'percentage_discount' | 'amount_discount';

export const TYPE_RULE_LABELS: Record<TypeRuleType, string> = {
  fixed_price: 'Fixed price',
  percentage_discount: '% off base price',
  amount_discount: 'Amount off base price',
};

export interface CustomerTypePrice {
  customerTypeSkuPriceId: string;
  customerTypeId: string;
  customerTypeName: string;
  sku: SkuSummary;
  ruleType: TypeRuleType;
  fixedPrice: number | null;
  discountPercent: number | null;
  discountAmount: number | null;
  currencyCode: string;
  minQuantity: number | null;
  maxQuantity: number | null;
  priority: number;
  effectiveFrom: string;
  effectiveTo: string | null;
  description: string;
  isActive: boolean;
  isEffectiveToday: boolean;
}

export interface CustomerTypePriceInput {
  customerTypeId?: string;
  productSkuId?: string;
  ruleType: TypeRuleType;
  value: number;
  minQuantity: number | null;
  maxQuantity: number | null;
  priority: number | null;
  effectiveFrom: string | null;
  effectiveTo: string | null;
  description: string;
  reason?: string;
}

export interface PriceListAssignment {
  customerPriceListAssignmentId: string;
  priceListId: string;
  priceListCode: string;
  priceListName: string;
  currencyCode: string;
  effectiveFrom: string;
  effectiveTo: string | null;
  isActive: boolean;
  isCurrent: boolean;
  reason: string | null;
}

export interface PriceListAssignments {
  customerId: string;
  currentAssignment: PriceListAssignment | null;
  assignments: PriceListAssignment[];
}

export interface PricingConflict {
  ruleKind: string;
  ruleId: string;
  description: string;
  price: number | null;
  minQuantity: number | null;
  maxQuantity: number | null;
  priority: number | null;
}

export interface ResolvedPrice {
  status: string;
  productSkuId: string;
  skuCode: string | null;
  customerId: string | null;
  quantity: number | null;
  pricingDate: string;
  sellingPrice: number | null;
  basePrice: number | null;
  discountAmount: number | null;
  discountPercent: number | null;
  lineAmount: number | null;
  currencyCode: string | null;
  pricingSource: PricingSource | null;
  appliedRule: { ruleKind: string; description: string; minQuantity: number | null; maxQuantity: number | null; priority: number | null; effectiveFrom: string; effectiveTo: string | null } | null;
  priceListCode: string | null;
  basePriceSource: PricingSource | null;
  conflicts: PricingConflict[];
  override: { originalPrice: number | null; overridePrice: number; reason: string; appliedAt: string } | null;
  explanation: string[];
  message: string;
}

export interface CustomerPricingHistoryEntry {
  customerPricingHistoryId: string;
  ruleKind: 'customer_sku_price' | 'customer_type_price' | 'price_list_assignment';
  action: string;
  skuCode: string | null;
  previousPrice: number | null;
  newPrice: number | null;
  previousValues: string | null;
  newValues: string | null;
  reason: string;
  changedByName: string | null;
  changedAt: string;
}

/** "any quantity", "10+", "up to 9", "5–20" */
export function quantityRange(min: number | null, max: number | null): string {
  if (min === null && max === null) return 'any quantity';
  if (max === null) return `${min}+`;
  if (min === null) return `up to ${max}`;
  return `${min}–${max}`;
}

/** Client-side mirror of the API's date rule: start today or later, end on or after start. */
export function dateProblem(from: string, to: string, today: string, startChanged = true): string | null {
  if (startChanged && from && from < today) return 'The start date must be today or later.';
  if (to && from && to < from) return 'The end date must be on or after the start date.';
  return null;
}
