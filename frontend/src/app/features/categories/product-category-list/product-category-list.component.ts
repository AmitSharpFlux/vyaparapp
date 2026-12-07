import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { catchError, combineLatest, debounceTime, distinctUntilChanged, map, Observable, of, startWith, switchMap } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { problemDetail } from '../../../shared/validation/form-validators';
import { CataloguePermissions, ProductCategory } from '../product-category.models';
import { ProductCategoryService } from '../product-category.service';

type State = { status: 'loading' } | { status: 'error' } | { status: 'ready'; items: ProductCategory[] };

/** Flat, searchable list of all categories in tree order. */
@Component({
  selector: 'app-product-category-list',
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './product-category-list.component.html',
})
export class ProductCategoryListComponent {
  private readonly categories = inject(ProductCategoryService);
  private readonly auth = inject(AuthenticationService);

  protected readonly canManage = computed(() => this.auth.hasPermission(CataloguePermissions.manageCategories));
  protected readonly searchControl = new FormControl('', { nonNullable: true });
  protected readonly status = signal<'active' | 'inactive' | 'all'>('all');
  protected readonly busy = signal<string | null>(null);
  protected readonly message = signal<{ text: string; error: boolean } | null>(null);
  private readonly reload = signal(0);

  private readonly search = toSignal(
    this.searchControl.valueChanges.pipe(debounceTime(300), map((v) => v.trim()), distinctUntilChanged(), takeUntilDestroyed(inject(DestroyRef))),
    { initialValue: '' },
  );

  private readonly state = toSignal(
    combineLatest([toObservable(this.search), toObservable(this.status), toObservable(this.reload)]).pipe(
      switchMap(([search, status]) =>
        this.categories.list({ search, isActive: status === 'all' ? null : status === 'active' }).pipe(
          map((items): State => ({ status: 'ready', items })),
          catchError(() => of<State>({ status: 'error' })),
          startWith<State>({ status: 'loading' }),
        ),
      ),
    ),
    { initialValue: { status: 'loading' } as State },
  );

  protected readonly items = computed(() => {
    const s = this.state();
    return s.status === 'ready' ? s.items : null;
  });
  protected readonly failed = computed(() => this.state().status === 'error');
  protected readonly filtered = computed(() => !!this.search() || this.status() !== 'all');

  protected indent(level: number): string {
    return `${(level - 1) * 18}px`;
  }

  protected toggle(category: ProductCategory): void {
    const deactivating = category.isActive;
    if (deactivating && !confirm(`Deactivate "${category.categoryName}"${category.subcategoryCount ? ' and all its subcategories' : ''}? Products keep their category.`)) return;
    this.run(category.productCategoryId, this.categories.setActivation(category.productCategoryId, !deactivating), (r) =>
      deactivating ? `Deactivated ${r.deactivatedCount} categor${r.deactivatedCount === 1 ? 'y' : 'ies'}.` : `"${category.categoryName}" is active again.`,
    );
  }

  protected remove(category: ProductCategory): void {
    if (!confirm(`Delete "${category.categoryName}"? This cannot be undone.`)) return;
    this.run(category.productCategoryId, this.categories.delete(category.productCategoryId), () => `"${category.categoryName}" deleted.`);
  }

  protected retry(): void {
    this.reload.update((v) => v + 1);
  }

  private run<T>(id: string, request: Observable<T>, done: (result: T) => string): void {
    this.busy.set(id);
    this.message.set(null);
    request.subscribe({
      next: (result) => {
        this.busy.set(null);
        this.message.set({ text: done(result), error: false });
        this.retry();
      },
      error: (error) => {
        this.busy.set(null);
        this.message.set({ text: problemDetail(error), error: true });
      },
    });
  }
}
