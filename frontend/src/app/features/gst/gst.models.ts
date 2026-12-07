export const GstPermissions = {
  view: 'shops.view',
  manage: 'shop_settings.manage',
  calculate: 'pricing.view',
} as const;

export interface GstTaxRate {
  gstTaxRateId: string;
  shopId: string;
  rateCode: string;
  rateName: string;
  ratePercentage: number;
  effectiveFrom: string;
  effectiveTo: string | null;
  createdAt: string;
  updatedAt: string;
}

export interface GstTaxRateInput {
  rateCode: string;
  rateName: string;
  ratePercentage: number;
  effectiveFrom: string;
  effectiveTo: string | null;
}

export interface ProductTaxConfiguration {
  productTaxConfigurationId: string;
  shopId: string;
  productId: string;
  productSkuId: string | null;
  gstTaxRateId: string | null;
  rateCode: string | null;
  rateName: string | null;
  ratePercentage: number | null;
  isTaxExempt: boolean;
  hsnSacCode: string | null;
  updatedAt: string;
}

export interface ProductTaxConfigurationInput {
  productSkuId: string | null;
  gstTaxRateId: string | null;
  isTaxExempt: boolean;
  hsnSacCode: string | null;
}

export interface GstCalculationRequest {
  placeOfSupplyState: string;
  asOfDate: string | null;
  lines: { productSkuId: string; quantity: number; unitPrice: number }[];
}

export interface GstCalculationLine {
  productSkuId: string;
  quantity: number;
  unitPrice: number;
  taxableAmount: number;
  gstRate: number;
  cgstAmount: number;
  sgstAmount: number;
  igstAmount: number;
  totalTaxAmount: number;
  finalLineAmount: number;
  isTaxExempt: boolean;
  hsnSacCode: string | null;
}

export interface GstCalculation {
  shopId: string;
  asOfDate: string;
  priceMode: 'inclusive' | 'exclusive';
  placeOfSupplyState: string;
  lines: GstCalculationLine[];
  summary: {
    totalTaxableAmount: number;
    totalCgst: number;
    totalSgst: number;
    totalIgst: number;
    totalTax: number;
    grandTotal: number;
  };
}

export function todayIso(): string {
  const now = new Date();
  return new Date(now.getTime() - now.getTimezoneOffset() * 60000).toISOString().slice(0, 10);
}
