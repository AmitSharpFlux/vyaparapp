export interface CategorySummary {
  productCategoryId: string;
  categoryCode: string;
  categoryName: string;
  path: string[];
  isActive: boolean;
}

export interface ProductListItem {
  productId: string;
  productCode: string;
  productName: string;
  brand: string | null;
  barcode: string | null;
  imageUrl: string | null;
  category: CategorySummary;
  isActive: boolean;
  createdAt: string;
  updatedAt: string;
}

export interface ProductAttributeAssignment {
  productAttributeId: string;
  attributeCode: string;
  attributeName: string;
  dataType: AttributeDataType;
  isVariantDimension: boolean;
  isAttributeActive: boolean;
  productAttributeValueId: string | null;
  /** Product-level value (list value or text); null when it will be set per variant. */
  value: string | null;
}

export interface Product extends ProductListItem {
  description: string | null;
  /** Unit for stock and pack contents (kg, L, pcs); required before packaging. */
  baseUnit: { measurementUnitId: string; unitCode: string; unitName: string; symbol: string; unitCategory: string; allowsDecimal: boolean } | null;
  attributes: ProductAttributeAssignment[];
}

export interface ProductInput {
  productName: string;
  productCode: string | null;
  productCategoryId: string;
  baseUnitId: string | null;
  brand: string | null;
  description: string | null;
  barcode: string | null;
}

export interface AssignmentInput {
  productAttributeId: string;
  productAttributeValueId: string | null;
  textValue: string | null;
}

export interface ProductSearch {
  search?: string;
  categoryId?: string;
  includeSubcategories?: boolean;
  isActive?: boolean | null;
  sortBy?: 'name' | 'code' | 'createdAt';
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

export type AttributeDataType = 'text' | 'list';

export interface AttributeValue {
  productAttributeValueId: string;
  value: string;
  displayOrder: number;
  isActive: boolean;
}

export interface ProductAttribute {
  productAttributeId: string;
  attributeCode: string;
  attributeName: string;
  dataType: AttributeDataType;
  description: string | null;
  isVariantDimension: boolean;
  displayOrder: number;
  isActive: boolean;
  values: AttributeValue[];
  productCount: number | null;
  createdAt: string;
  updatedAt: string;
}

export interface ProductAttributeInput {
  attributeName: string;
  attributeCode?: string | null;
  dataType: AttributeDataType;
  description: string | null;
  isVariantDimension: boolean;
  displayOrder: number;
  values?: string[];
}

/** Matches the API limit for product and category images. */
export const MAX_IMAGE_BYTES = 2 * 1024 * 1024;
