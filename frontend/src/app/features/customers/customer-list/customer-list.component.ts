import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { catchError, debounceTime, distinctUntilChanged, map, of, startWith, switchMap } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { CustomerListItem, CustomerPermissions, CustomerSearch, PagedResult } from '../customer.models';
import { CustomerService } from '../customer.service';

type LoadState = { status: 'loading' } | { status: 'error' } | { status: 'ready'; page: PagedResult<CustomerListItem> };

@Component({
  selector: 'app-customer-list',
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './customer-list.component.html',
})
export class CustomerListComponent {
  private readonly customers = inject(CustomerService);
  private readonly auth = inject(AuthenticationService);

  protected readonly permissions = CustomerPermissions;
  protected readonly can = (code: string) => this.auth.hasPermission(code);
  protected readonly types = toSignal(this.customers.types().pipe(catchError(() => of([]))), { initialValue: [] });

  protected readonly searchControl = new FormControl('', { nonNullable: true });
  protected readonly criteria = signal<CustomerSearch>({ scope: 'shop', sortBy: 'name', sortDirection: 'asc', page: 1, pageSize: 20, isActive: true });
  private readonly reload = signal(0);

  private readonly state = toSignal(
    toObservable(computed(() => ({ ...this.criteria(), reload: this.reload() }))).pipe(
      switchMap(({ reload: _reload, ...criteria }) =>
        this.customers.search(criteria).pipe(
          map((page): LoadState => ({ status: 'ready', page })),
          catchError(() => of<LoadState>({ status: 'error' })),
          startWith<LoadState>({ status: 'loading' }),
        ),
      ),
    ),
    { initialValue: { status: 'loading' } as LoadState },
  );

  protected readonly loading = computed(() => this.state().status === 'loading');
  protected readonly failed = computed(() => this.state().status === 'error');
  protected readonly page = computed(() => {
    const state = this.state();
    return state.status === 'ready' ? state.page : null;
  });
  protected readonly hasFilters = computed(() => {
    const c = this.criteria();
    return !!c.search || !!c.customerTypeId || c.isActive !== true || c.scope === 'all';
  });

  constructor() {
    // Debounced search: wait for typing to pause, and only query when the term actually changes.
    this.searchControl.valueChanges
      .pipe(debounceTime(350), map((value) => value.trim()), distinctUntilChanged(), takeUntilDestroyed(inject(DestroyRef)))
      .subscribe((search) => this.patch({ search: search || undefined }));
  }

  protected patch(change: Partial<CustomerSearch>): void {
    this.criteria.update((current) => ({ ...current, ...change, page: change.page ?? 1 }));
  }

  protected setStatus(value: string): void {
    this.patch({ isActive: value === 'all' ? null : value === 'active' });
  }

  protected setSort(value: string): void {
    const [sortBy, sortDirection] = value.split(':') as [CustomerSearch['sortBy'], CustomerSearch['sortDirection']];
    this.patch({ sortBy, sortDirection });
  }

  protected statusValue(): string {
    const active = this.criteria().isActive;
    return active === null || active === undefined ? 'all' : active ? 'active' : 'inactive';
  }

  protected clearFilters(): void {
    this.searchControl.setValue('', { emitEvent: false });
    this.criteria.set({ scope: 'shop', sortBy: 'name', sortDirection: 'asc', page: 1, pageSize: 20, isActive: true });
  }

  protected retry(): void {
    this.reload.update((value) => value + 1);
  }
}
