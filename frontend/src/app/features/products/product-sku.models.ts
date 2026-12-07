export type UnitCategory = 'weight' | 'volume' | 'count' | 'length';

export const UNIT_CATEGORIES: { value: UnitCategory; label: string }[] = [
  { value: 'weight', label: 'Weight' },
  { value: 'volume', label: 'Volume' },
  { value: 'count', label: 'Count' },
  { value: 'length', label: 'Length' },
];

export const SkuPermissions = {
  viewVariants: 'products.variants.view',
  manageVariants: 'products.variants.manage',
  viewSkus: 'products.skus.view',
  manageSkus: 'products.skus.manage',
  manageUnits: 'products.units.manage',
  managePackaging: 'products.packaging.manage',
} as const;

export interface UnitSummary {
  measurementUnitId: string;
  unitCode: string;
  unitName: string;
  symbol: string;
  unitCategory: UnitCategory;
  allowsDecimal: boolean;
}

export interface MeasurementUnit extends UnitSummary {
  isSystemUnit: boolean;
  displayOrder: number;
  isActive: boolean;
}

export interface UnitConversion {
  unitConversionId: string;
  fromUnit: UnitSummary;
  toUnit: UnitSummary;
  unitCategory: UnitCategory;
  factor: number;
  isSystemConversion: boolean;
  description: string;
}

export interface ConversionResult {
  quantity: number;
  fromUnit: UnitSummary;
  convertedQuantity: number;
  toUnit: UnitSummary;
  factor: number;
}

export interface VariantAttributeValue {
  productAttributeId: string;
  attributeCode: string;
  attributeName: string;
  productAttributeValueId: string | null;
  value: string;
}

export interface ProductVariant {
  productVariantId: string;
  productId: string;
  variantCode: string;
  variantName: string;
  description: string | null;
  displayOrder: number;
  isActive: boolean;
  attributes: VariantAttributeValue[];
  createdAt: string;
  updatedAt: string;
}

export interface VariantAttributeDefinition {
  productAttributeId: string;
  attributeCode: string;
  attributeName: string;
  dataType: 'text' | 'list';
  isVariantDimension: boolean;
  isActive: boolean;
  values: { productAttributeValueId: string; value: string; displayOrder: number; isActive: boolean }[];
}

export interface VariantInput {
  variantName: string;
  variantCode: string | null;
  description: string | null;
  displayOrder: number;
  attributes: { productAttributeId: string; productAttributeValueId: string | null; textValue: string | null }[];
}

export type PackagingType = 'loose' | 'fixed';

export interface PackagingOption {
  productPackagingOptionId: string;
  productId: string;
  productVariantId: string | null;
  packagingType: PackagingType;
  packagingName: string;
  sellingUnit: UnitSummary;
  packQuantity: number | null;
  packUnit: UnitSummary | null;
  innerPackagingOptionId: string | null;
  innerPackagingName: string | null;
  quantityStep: number | null;
  baseQuantity: number;
  baseUnit: UnitSummary;
  allowsDecimalQuantity: boolean;
  description: string;
  displayOrder: number;
  isActive: boolean;
}

export interface PackagingInput {
  packagingType: PackagingType;
  packagingName: string | null;
  productVariantId: string | null;
  sellingUnitId: string;
  packQuantity: number | null;
  packUnitId: string | null;
  innerPackagingOptionId: string | null;
  quantityStep: number | null;
  displayOrder: number;
}

export interface ProductSku {
  productSkuId: string;
  skuCode: string;
  barcode: string | null;
  product: { productId: string; productCode: string; productName: string; isActive: boolean };
  variant: { productVariantId: string; variantCode: string; variantName: string; isActive: boolean } | null;
  productPackagingOptionId: string;
  packagingName: string;
  packagingType: PackagingType;
  packagingDescription: string;
  sellingUnit: UnitSummary;
  packQuantity: number | null;
  packUnit: UnitSummary | null;
  innerPackagingName: string | null;
  baseUnit: UnitSummary;
  conversionFactorToBase: number;
  isLoose: boolean;
  allowsDecimalQuantity: boolean;
  quantityStep: number;
  minOrderQuantity: number;
  maxOrderQuantity: number | null;
  isActive: boolean;
  isSellable: boolean;
  displayName: string;
  createdAt: string;
  updatedAt: string;
}

export interface SkuInput {
  productVariantId: string | null;
  productPackagingOptionId: string;
  skuCode: string | null;
  barcode: string | null;
  minOrderQuantity: number | null;
  maxOrderQuantity: number | null;
}

export interface QuantityCheck {
  isValid: boolean;
  quantity: number;
  baseQuantity: number;
  baseUnit: UnitSummary;
  errors: string[];
}

export type MatchStatus = 'exact' | 'single' | 'ambiguous' | 'none';

export interface SkuMatch {
  query: string;
  status: MatchStatus;
  requiresConfirmation: boolean;
  selectedSkuId: string | null;
  matchCount: number;
  truncated: boolean;
  message: string;
  products: {
    product: ProductSku['product'];
    variants: { variant: ProductSku['variant']; skus: ProductSku[] }[];
  }[];
}

/** Formats quantities without trailing zeros: 25, 0.5, 1.25. */
export function formatQuantity(value: number | null | undefined): string {
  if (value === null || value === undefined) return '';
  return Number(value.toFixed(6)).toString();
}

/** Client-side mirror of the API's quantity rules, for instant feedback (the API re-checks). */
export function quantityProblems(sku: Pick<ProductSku, 'isLoose' | 'allowsDecimalQuantity' | 'quantityStep' | 'minOrderQuantity' | 'maxOrderQuantity' | 'sellingUnit' | 'packagingName'>, quantity: number): string[] {
  if (!(quantity > 0)) return ['Enter a quantity greater than zero.'];
  const problems: string[] = [];
  const whole = Number.isInteger(quantity);
  const scaled = Math.round(quantity * 10000);
  if (Math.abs(scaled - quantity * 10000) > 1e-6) problems.push('Use at most 4 decimal places.');
  else if (!sku.isLoose && !whole) problems.push(`${sku.packagingName} is sold in whole packs.`);
  else if (sku.isLoose && !sku.allowsDecimalQuantity && !whole) problems.push(`${sku.sellingUnit.unitName} quantities must be whole numbers.`);
  else if (sku.isLoose && scaled % Math.round(sku.quantityStep * 10000) !== 0) problems.push(`Sold in steps of ${formatQuantity(sku.quantityStep)} ${sku.sellingUnit.symbol}.`);
  if (quantity < sku.minOrderQuantity) problems.push(`The minimum order is ${formatQuantity(sku.minOrderQuantity)} ${sku.sellingUnit.symbol}.`);
  if (sku.maxOrderQuantity !== null && quantity > sku.maxOrderQuantity) problems.push(`The maximum order is ${formatQuantity(sku.maxOrderQuantity)} ${sku.sellingUnit.symbol}.`);
  return problems;
}
