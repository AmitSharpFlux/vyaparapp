import { NgTemplateOutlet } from '@angular/common';
import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { problemDetail } from '../../../shared/validation/form-validators';
import { CataloguePermissions, ProductCategory, ProductCategoryTreeNode } from '../product-category.models';
import { ProductCategoryService } from '../product-category.service';

/** Category hierarchy: expand and collapse, select a category to see its details and act on it. */
@Component({
  selector: 'app-product-category-tree',
  imports: [RouterLink, NgTemplateOutlet],
  templateUrl: './product-category-tree.component.html',
  styleUrl: './product-category-tree.component.scss',
})
export class ProductCategoryTreeComponent implements OnInit {
  private readonly categories = inject(ProductCategoryService);
  private readonly auth = inject(AuthenticationService);

  protected readonly canManage = computed(() => this.auth.hasPermission(CataloguePermissions.manageCategories));
  protected readonly includeInactive = signal(false);
  protected readonly tree = signal<ProductCategoryTreeNode[] | null>(null);
  protected readonly loadError = signal(false);
  protected readonly expanded = signal(new Set<string>());
  protected readonly selected = signal<ProductCategory | null>(null);
  protected readonly busy = signal(false);
  protected readonly message = signal<{ text: string; error: boolean } | null>(null);

  ngOnInit(): void {
    this.load();
  }

  protected load(): void {
    this.loadError.set(false);
    this.categories.tree(this.includeInactive()).subscribe({
      next: (nodes) => {
        this.tree.set(nodes);
        if (this.expanded().size === 0) this.expanded.set(new Set(nodes.map((n) => n.productCategoryId)));
      },
      error: () => this.loadError.set(true),
    });
  }

  protected setIncludeInactive(value: boolean): void {
    this.includeInactive.set(value);
    this.load();
  }

  protected toggle(node: ProductCategoryTreeNode): void {
    this.expanded.update((set) => {
      const next = new Set(set);
      if (next.has(node.productCategoryId)) next.delete(node.productCategoryId);
      else next.add(node.productCategoryId);
      return next;
    });
  }

  protected expandAll(open: boolean): void {
    const ids = new Set<string>();
    const walk = (nodes: ProductCategoryTreeNode[]) => nodes.forEach((n) => (ids.add(n.productCategoryId), walk(n.children)));
    if (open) walk(this.tree() ?? []);
    this.expanded.set(ids);
  }

  protected select(node: ProductCategoryTreeNode): void {
    this.message.set(null);
    this.categories.get(node.productCategoryId).subscribe({
      next: (category) => this.selected.set(category),
      error: (error) => this.message.set({ text: problemDetail(error, 'The category could not be loaded.'), error: true }),
    });
  }

  protected toggleActive(): void {
    const c = this.selected()!;
    if (c.isActive && !confirm(`Deactivate "${c.categoryName}"${c.subcategoryCount ? ' and all its subcategories' : ''}?`)) return;
    this.busy.set(true);
    this.categories.setActivation(c.productCategoryId, !c.isActive).subscribe({
      next: (result) => {
        this.busy.set(false);
        this.selected.set(result.category);
        this.message.set({ text: c.isActive ? `Deactivated ${result.deactivatedCount} categor${result.deactivatedCount === 1 ? 'y' : 'ies'}.` : 'Category activated.', error: false });
        this.load();
      },
      error: (error) => {
        this.busy.set(false);
        this.message.set({ text: problemDetail(error), error: true });
      },
    });
  }

  protected remove(): void {
    const c = this.selected()!;
    if (!confirm(`Delete "${c.categoryName}"? This cannot be undone.`)) return;
    this.busy.set(true);
    this.categories.delete(c.productCategoryId).subscribe({
      next: () => {
        this.busy.set(false);
        this.selected.set(null);
        this.message.set({ text: `"${c.categoryName}" deleted.`, error: false });
        this.load();
      },
      error: (error) => {
        this.busy.set(false);
        this.message.set({ text: problemDetail(error), error: true });
      },
    });
  }
}
