import { Component, inject, input, OnInit, output, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { problemDetail } from '../../../shared/validation/form-validators';
import { ProductVariant } from '../product-sku.models';
import { ProductVariantService } from '../product-variant.service';

/** Variants of one product, shown on the product page. */
@Component({
  selector: 'app-product-variant-list',
  imports: [RouterLink],
  template: `
    <section class="ui-card" id="variants">
      <div class="ui-page-heading" style="margin-bottom: 12px">
        <div>
          <h2>Variants</h2>
          <p>Varieties or grades of this product, e.g. Basmati and Kolam rice. Optional: products can be sold without variants.</p>
        </div>
        @if (canManage()) { <a class="ui-btn ui-btn-secondary" [routerLink]="['/products', productId(), 'variants', 'new']">+ Add variant</a> }
      </div>
      @if (message(); as m) { <p class="ui-alert" [class.ui-alert-success]="!m.error" role="status">{{ m.text }}</p> }
      @if (variants(); as list) {
        @if (list.length) {
          <table class="ui-table ui-table-stack">
            <thead><tr><th>Variant</th><th>Code</th><th>Attributes</th><th>Status</th><th></th></tr></thead>
            <tbody>
              @for (v of list; track v.productVariantId) {
                <tr>
                  <td><strong>{{ v.variantName }}</strong></td>
                  <td data-label="Code">{{ v.variantCode }}</td>
                  <td data-label="Attributes">
                    @for (a of v.attributes; track a.productAttributeId) { <div>{{ a.attributeName }}: {{ a.value }}</div> } @empty { <span class="ui-muted">—</span> }
                  </td>
                  <td>@if (v.isActive) { <span class="ui-badge">Active</span> } @else { <span class="ui-badge ui-badge-muted">Inactive</span> }</td>
                  <td>
                    @if (canManage()) {
                      <div class="ui-actions">
                        <a class="ui-btn ui-btn-secondary" [routerLink]="['/products', productId(), 'variants', v.productVariantId, 'edit']">Edit</a>
                        <button class="ui-btn ui-btn-secondary" type="button" [disabled]="busy()" (click)="toggle(v)">{{ v.isActive ? 'Deactivate' : 'Activate' }}</button>
                      </div>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        } @else {
          <div class="ui-empty"><strong>No variants.</strong>SKUs can be created for the product directly.</div>
        }
      } @else if (failed()) {
        <p class="ui-alert" role="alert">Variants could not be loaded.</p>
      } @else {
        <p class="ui-muted">Loading variants…</p>
      }
    </section>
  `,
})
export class ProductVariantListComponent implements OnInit {
  readonly productId = input.required<string>();
  readonly canManage = input(false);
  /** Emits after a change that affects SKUs (deactivation cascades to SKUs). */
  readonly changed = output<void>();

  private readonly service = inject(ProductVariantService);
  protected readonly variants = signal<ProductVariant[] | null>(null);
  protected readonly failed = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal<{ text: string; error: boolean } | null>(null);

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.service.list(this.productId()).subscribe({ next: (list) => this.variants.set(list), error: () => this.failed.set(true) });
  }

  protected toggle(v: ProductVariant): void {
    if (v.isActive && !confirm(`Deactivate ${v.variantName}? Its SKUs are deactivated too.`)) return;
    this.busy.set(true);
    this.service.setActivation(v.productVariantId, !v.isActive).subscribe({
      next: (result) => {
        this.busy.set(false);
        this.message.set({ text: v.isActive ? `${v.variantName} deactivated with ${result.deactivatedSkuCount} SKU(s).` : `${v.variantName} activated. Reactivate its SKUs individually.`, error: false });
        this.load();
        this.changed.emit();
      },
      error: (error) => {
        this.busy.set(false);
        this.message.set({ text: problemDetail(error), error: true });
      },
    });
  }
}
