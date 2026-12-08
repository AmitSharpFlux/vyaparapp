import { AuthResponse } from '../../core/auth/authentication.service';

export interface ReferenceOption {
  code: string;
  label: string;
}

export interface ShopReferenceData {
  businessTypes: ReferenceOption[];
  languages: ReferenceOption[];
  dateFormats: ReferenceOption[];
  currencies: ReferenceOption[];
  gstCalculationModes: ReferenceOption[];
  priceLockModes: ReferenceOption[];
  allowedLogoContentTypes: string[];
  maxLogoBytes: number;
}

/** Editable shop profile fields (registration and update). */
export interface ShopProfileInput {
  shopName: string;
  legalBusinessName: string | null;
  businessType: string;
  ownerName: string;
  mobileNumber: string;
  email: string;
  address: string;
  city: string;
  state: string;
  country: string;
  pinCode: string;
  gstin: string | null;
  panNumber: string | null;
  description: string | null;
}

export interface Shop extends Omit<ShopProfileInput, 'businessType'> {
  shopId: string;
  tenantId: string;
  businessType: string | null;
  logoUrl: string | null;
  shopCode: string | null;
  isDefault: boolean;
  isActive: boolean;
  isCurrent: boolean;
  createdAt: string;
  updatedAt: string;
}

export interface ShopRegistrationResponse {
  shop: Shop;
  session: AuthResponse;
}

export interface ShopSettings {
  shopId: string;
  general: {
    displayName: string | null;
    defaultLanguage: string;
    timeZone: string;
    dateFormat: string;
    currencyCode: string;
  };
  billing: {
    invoiceFooterText: string | null;
    invoiceTermsText: string | null;
    invoicePaymentInstructions: string | null;
    showLogoOnInvoice: boolean;
    defaultPaymentTermsDays: number;
  };
  tax: {
    gstEnabled: boolean;
    gstCalculationMode: string;
    businessGstin: string | null;
  };
  orders: {
    priceLockMode: string;
    orderNumberPrefix: string;
    requireOwnerConfirmation: boolean;
    allowPartialFulfillment: boolean;
  };
  inventory: {
    inventoryEnabled: boolean;
    allowNegativeStock: boolean;
  };
  isPersisted: boolean;
  updatedAt: string | null;
}

export type UpdateShopSettingsRequest = Pick<ShopSettings, 'general' | 'billing' | 'tax' | 'orders' | 'inventory'>;

export const ShopPermissions = {
  view: 'shops.view',
  manage: 'shops.manage',
  manageSettings: 'shop_settings.manage',
} as const;
