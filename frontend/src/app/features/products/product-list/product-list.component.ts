import { Component, computed, DestroyRef, inject, input, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { catchError, debounceTime, distinctUntilChanged, map, of, startWith, switchMap } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { categoryOptions, CataloguePermissions, ProductCategory } from '../../categories/product-category.models';
import { ProductCategoryService } from '../../categories/product-category.service';
import { PagedResult, ProductListItem, ProductSearch } from '../product.models';
import { ProductService } from '../product.service';

type State = { status: 'loading' } | { status: 'error' } | { status: 'ready'; page: PagedResult<ProductListItem> };

const DEFAULTS: ProductSearch = { sortBy: 'name', sortDirection: 'asc', page: 1, pageSize: 20, isActive: true, includeSubcategories: true };

/** Product catalogue with debounced search, category filter (including subcategories), status, sorting and paging. */
@Component({
  selector: 'app-product-list',
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './product-list.component.html',
  styles: `
    .thumb { width: 44px; height: 44px; font-size: 1rem; border-radius: 10px; }
    .name { display: flex; gap: 12px; align-items: center; }
  `,
})
export class ProductListComponent implements OnInit {
  /** Query parameter, e.g. from the category screens. */
  readonly categoryId = input<string>();

  private readonly products = inject(ProductService);
  private readonly auth = inject(AuthenticationService);

  protected readonly permissions = CataloguePermissions;
  protected readonly can = (code: string) => this.auth.hasPermission(code);
  protected readonly categories = toSignal(inject(ProductCategoryService).list().pipe(catchError(() => of([] as ProductCategory[]))), { initialValue: [] as ProductCategory[] });
  protected readonly categoryChoices = computed(() => categoryOptions(this.categories()));
  protected readonly searchControl = new FormControl('', { nonNullable: true });
  protected readonly criteria = signal<ProductSearch>({ ...DEFAULTS });
  private readonly reload = signal(0);

  private readonly state = toSignal(
    toObservable(computed(() => ({ criteria: this.criteria(), reload: this.reload() }))).pipe(
      switchMap(({ criteria }) =>
        this.products.search(criteria).pipe(
          map((page): State => ({ status: 'ready', page })),
          catchError(() => of<State>({ status: 'error' })),
          startWith<State>({ status: 'loading' }),
        ),
      ),
    ),
    { initialValue: { status: 'loading' } as State },
  );

  protected readonly loading = computed(() => this.state().status === 'loading');
  protected readonly failed = computed(() => this.state().status === 'error');
  protected readonly page = computed(() => {
    const s = this.state();
    return s.status === 'ready' ? s.page : null;
  });
  protected readonly hasFilters = computed(() => {
    const c = this.criteria();
    return !!c.search || !!c.categoryId || c.isActive !== true;
  });

  constructor() {
    this.searchControl.valueChanges
      .pipe(debounceTime(350), map((v) => v.trim()), distinctUntilChanged(), takeUntilDestroyed(inject(DestroyRef)))
      .subscribe((search) => this.patch({ search: search || undefined }));
  }

  ngOnInit(): void {
    if (this.categoryId()) this.patch({ categoryId: this.categoryId() });
  }

  protected patch(change: Partial<ProductSearch>): void {
    this.criteria.update((current) => ({ ...current, ...change, page: change.page ?? 1 }));
  }

  protected statusValue(): string {
    const active = this.criteria().isActive;
    return active === null || active === undefined ? 'all' : active ? 'active' : 'inactive';
  }

  protected setStatus(value: string): void {
    this.patch({ isActive: value === 'all' ? null : value === 'active' });
  }

  protected setSort(value: string): void {
    const [sortBy, sortDirection] = value.split(':') as [ProductSearch['sortBy'], ProductSearch['sortDirection']];
    this.patch({ sortBy, sortDirection });
  }

  protected clearFilters(): void {
    this.searchControl.setValue('', { emitEvent: false });
    this.criteria.set({ ...DEFAULTS });
  }

  protected retry(): void {
    this.reload.update((v) => v + 1);
  }
}
