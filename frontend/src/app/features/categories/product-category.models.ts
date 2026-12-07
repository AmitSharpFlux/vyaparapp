export const CataloguePermissions = {
  view: 'products.view',
  create: 'products.create',
  update: 'products.update',
  activate: 'products.delete',
  manageCategories: 'products.categories.manage',
  manageAttributes: 'products.attributes.manage',
  manageImages: 'products.images.manage',
} as const;

export interface ProductCategory {
  productCategoryId: string;
  parentCategoryId: string | null;
  categoryCode: string;
  categoryName: string;
  description: string | null;
  imageUrl: string | null;
  displayOrder: number;
  isActive: boolean;
  level: number;
  /** Names from the top level down to this category. */
  path: string[];
  subcategoryCount: number;
  productCount: number;
  createdAt: string;
  updatedAt: string;
}

export interface ProductCategoryTreeNode {
  productCategoryId: string;
  categoryCode: string;
  categoryName: string;
  imageUrl: string | null;
  displayOrder: number;
  isActive: boolean;
  level: number;
  productCount: number;
  totalProductCount: number;
  children: ProductCategoryTreeNode[];
}

export interface ProductCategoryInput {
  categoryName: string;
  categoryCode: string | null;
  description: string | null;
  parentCategoryId: string | null;
  displayOrder: number;
}

export interface CategorySearch {
  search?: string;
  isActive?: boolean | null;
  parentCategoryId?: string;
  topLevelOnly?: boolean;
}

export interface CategoryOption {
  id: string;
  label: string;
  level: number;
  isActive: boolean;
}

/** Category options in tree order, indented by level, for selects. */
export function categoryOptions(categories: ProductCategory[]): CategoryOption[] {
  return categories.map((c) => ({
    id: c.productCategoryId,
    label: `${' '.repeat(c.level - 1)}${c.level > 1 ? '└ ' : ''}${c.categoryName}`,
    level: c.level,
    isActive: c.isActive,
  }));
}

/** Ids of a node and all nodes below it, e.g. to keep a category from being moved under itself. */
export function subtreeIds(nodes: ProductCategoryTreeNode[], rootId: string): Set<string> {
  const find = (list: ProductCategoryTreeNode[]): ProductCategoryTreeNode | null => {
    for (const node of list) {
      if (node.productCategoryId === rootId) return node;
      const found = find(node.children);
      if (found) return found;
    }
    return null;
  };
  const ids = new Set<string>();
  const collect = (node: ProductCategoryTreeNode) => {
    ids.add(node.productCategoryId);
    node.children.forEach(collect);
  };
  const root = find(nodes);
  if (root) collect(root);
  return ids;
}
