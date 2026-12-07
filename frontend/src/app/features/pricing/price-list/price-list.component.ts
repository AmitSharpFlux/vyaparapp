import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { problemDetail } from '../../../shared/validation/form-validators';
import { PRICE_LIST_TYPES, PriceList, PricingPermissions } from '../pricing.models';
import { PriceListService } from '../price-list.service';

/** Price lists of the active shop: status, default, dates, and quick actions (default, activate, copy). */
@Component({
  selector: 'app-price-list',
  imports: [RouterLink, ReactiveFormsModule],
  templateUrl: './price-list.component.html',
})
export class PriceListComponent implements OnInit {
  private readonly service = inject(PriceListService);
  private readonly auth = inject(AuthenticationService);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly permissions = PricingPermissions;
  protected readonly can = (code: string) => this.auth.hasPermission(code);
  protected readonly types = PRICE_LIST_TYPES;
  protected readonly lists = signal<PriceList[] | null>(null);
  protected readonly failed = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal<{ text: string; error: boolean } | null>(null);
  protected readonly search = signal('');
  protected readonly status = signal<'all' | 'active' | 'inactive'>('all');
  protected readonly copying = signal<PriceList | null>(null);

  protected readonly visible = computed(() => {
    const term = this.search().trim().toLowerCase();
    return (this.lists() ?? []).filter(
      (l) => (this.status() === 'all' || l.isActive === (this.status() === 'active')) && (!term || l.priceListName.toLowerCase().includes(term) || l.priceListCode.toLowerCase().includes(term)),
    );
  });

  protected readonly copyForm = this.fb.group({
    priceListName: ['', [Validators.required, Validators.maxLength(100)]],
    priceListType: ['wholesale'],
    adjustmentPercent: ['', Validators.pattern(/^-?\d+(\.\d{1,2})?$/)],
  });

  ngOnInit(): void {
    this.load();
  }

  protected load(): void {
    this.failed.set(false);
    this.service.list().subscribe({ next: (l) => this.lists.set(l), error: () => this.failed.set(true) });
  }

  protected typeLabel(type: string): string {
    return this.types.find((t) => t.value === type)?.label ?? type;
  }

  protected makeDefault(list: PriceList): void {
    this.run(this.service.setDefault(list.priceListId), (r) => `${list.priceListName} is now the default.${r.replacedDefaults.length ? ' Replaced: ' + r.replacedDefaults.join(', ') + '.' : ''}`);
  }

  protected toggle(list: PriceList): void {
    if (list.isActive && list.isDefault && !confirm(`${list.priceListName} is the default list. Without an active default, SKUs have no price for sale. Deactivate anyway?`)) return;
    this.run(this.service.setActivation(list.priceListId, !list.isActive), () => (list.isActive ? `${list.priceListName} deactivated.` : `${list.priceListName} activated.`));
  }

  protected startCopy(list: PriceList): void {
    this.copyForm.reset({ priceListName: `${list.priceListName} copy`, priceListType: list.priceListType, adjustmentPercent: '' });
    this.copying.set(list);
  }

  protected copy(): void {
    const source = this.copying();
    if (!source || this.copyForm.invalid) {
      this.copyForm.markAllAsTouched();
      return;
    }
    const v = this.copyForm.getRawValue();
    this.run(
      this.service.copy(source.priceListId, { priceListName: v.priceListName.trim(), priceListType: v.priceListType, adjustmentPercent: v.adjustmentPercent ? Number(v.adjustmentPercent) : null }),
      (r) => {
        this.copying.set(null);
        return `Created ${r.priceList.priceListName} with ${r.copiedPriceCount} price(s).`;
      },
    );
  }

  private run<T>(request: Observable<T>, done: (result: T) => string): void {
    this.busy.set(true);
    this.message.set(null);
    request.subscribe({
      next: (result) => {
        this.busy.set(false);
        this.message.set({ text: done(result), error: false });
        this.load();
      },
      error: (error) => {
        this.busy.set(false);
        this.message.set({ text: problemDetail(error), error: true });
      },
    });
  }
}
