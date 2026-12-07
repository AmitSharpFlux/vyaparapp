/** Permission codes checked by the API; the UI only hides what the user cannot do. */
export const CustomerPermissions = {
  view: 'customers.view',
  create: 'customers.create',
  update: 'customers.update',
  activate: 'customers.delete',
  import: 'customers.import',
  export: 'customers.export',
  manageCredit: 'customers.credit.manage',
} as const;

export interface CustomerType {
  customerTypeId: string;
  typeCode: string;
  typeName: string;
  isSystemType: boolean;
}

export interface CustomerListItem {
  customerId: string;
  customerCode: string;
  customerName: string;
  mobileNumber: string;
  whatsAppNumber: string | null;
  companyName: string | null;
  gstin: string | null;
  city: string;
  customerType: CustomerType;
  isActive: boolean;
  createdAt: string;
  updatedAt: string;
}

export interface CustomerAddress {
  customerAddressId: string;
  label: string | null;
  contactName: string | null;
  contactPhone: string | null;
  addressLine1: string;
  addressLine2: string | null;
  landmark: string | null;
  city: string;
  state: string;
  country: string;
  pinCode: string;
  isDefault: boolean;
  createdAt: string;
  updatedAt: string;
}

export interface CustomerCredit {
  creditAllowed: boolean;
  creditLimit: number;
  paymentDueDays: number;
  /** Only returned to users who can manage credit. */
  creditNotes: string | null;
  isConfigured: boolean;
  updatedAt: string | null;
}

export interface Customer {
  customerId: string;
  customerCode: string;
  customerName: string;
  mobileNumber: string;
  alternateMobileNumber: string | null;
  whatsAppNumber: string | null;
  email: string | null;
  customerType: CustomerType;
  companyName: string | null;
  gstin: string | null;
  panNumber: string | null;
  billingAddressLine1: string;
  billingAddressLine2: string | null;
  city: string;
  state: string;
  country: string;
  pinCode: string;
  notes: string | null;
  isActive: boolean;
  isInCurrentShop: boolean;
  shopCount: number;
  deliveryAddresses: CustomerAddress[];
  credit: CustomerCredit;
  createdAt: string;
  updatedAt: string;
}

export interface CustomerAddressInput {
  label: string | null;
  contactName: string | null;
  contactPhone: string | null;
  addressLine1: string;
  addressLine2: string | null;
  landmark: string | null;
  city: string;
  state: string;
  country: string;
  pinCode: string;
  isDefault: boolean;
}

export interface CustomerInput {
  customerName: string;
  mobileNumber: string;
  alternateMobileNumber: string | null;
  whatsAppNumber: string | null;
  email: string | null;
  customerTypeId: string;
  companyName: string | null;
  gstin: string | null;
  panNumber: string | null;
  billingAddressLine1: string;
  billingAddressLine2: string | null;
  city: string;
  state: string;
  country: string;
  pinCode: string;
  notes: string | null;
  /** Save even though possible duplicates were reported. */
  confirmDuplicate: boolean;
  /** Create only: an optional first delivery address. */
  deliveryAddress?: CustomerAddressInput | null;
}

export interface CustomerCreditInput {
  creditAllowed: boolean;
  creditLimit: number;
  paymentDueDays: number;
  creditNotes: string | null;
}

/** Values checked against existing customers; all optional. */
export interface DuplicateProbe {
  customerName?: string | null;
  mobileNumber?: string | null;
  alternateMobileNumber?: string | null;
  whatsAppNumber?: string | null;
  gstin?: string | null;
  email?: string | null;
  pinCode?: string | null;
}

export type DuplicateReason = 'mobile_number' | 'whatsapp_number' | 'gstin' | 'name_and_contact';

export interface PossibleDuplicate {
  customerId: string;
  customerCode: string;
  customerName: string;
  mobileNumber: string;
  gstin: string | null;
  city: string;
  isActive: boolean;
  reasons: DuplicateReason[];
}

export const DuplicateReasonLabels: Record<DuplicateReason, string> = {
  mobile_number: 'Same phone number',
  whatsapp_number: 'Same WhatsApp number',
  gstin: 'Same GSTIN',
  name_and_contact: 'Same name and PIN/email',
};

export interface CustomerSearch {
  search?: string;
  customerTypeId?: string;
  isActive?: boolean | null;
  scope?: 'shop' | 'all';
  sortBy?: 'name' | 'code' | 'createdAt' | 'updatedAt';
  sortDirection?: 'asc' | 'desc';
  page?: number;
  pageSize?: number;
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export type TabularFormat = 'csv' | 'xlsx';
export type DuplicateHandling = 'skip' | 'import';

export interface CustomerImportError {
  row: number;
  column: string | null;
  message: string;
}

export interface CustomerImportDuplicate {
  row: number;
  customerName: string;
  duplicateOfRow: number | null;
  existingCustomers: PossibleDuplicate[];
}

export interface CustomerImportResult {
  committed: boolean;
  totalRows: number;
  validRows: number;
  importedCount: number;
  skippedDuplicateCount: number;
  errors: CustomerImportError[];
  duplicates: CustomerImportDuplicate[];
}
