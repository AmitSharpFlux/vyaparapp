import { NgTemplateOutlet } from '@angular/common';
import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { applyServerErrors, errorMessage, problemDetail } from '../../../shared/validation/form-validators';
import { CataloguePermissions } from '../../categories/product-category.models';
import { ProductAttributeService } from '../product-attribute.service';
import { AttributeValue, ProductAttribute } from '../product.models';

/** Define product attributes (Variety, Grade, Origin…) and the values list attributes offer. */
@Component({
  selector: 'app-product-attribute-list',
  imports: [ReactiveFormsModule, RouterLink, NgTemplateOutlet],
  styles: `.value-input { padding: 9px 12px; border: 1px solid #cbd8cf; border-radius: 10px; }`,
  templateUrl: './product-attribute-list.component.html',
})
export class ProductAttributeListComponent implements OnInit {
  private readonly service = inject(ProductAttributeService);
  private readonly auth = inject(AuthenticationService);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly canManage = computed(() => this.auth.hasPermission(CataloguePermissions.manageAttributes));
  protected readonly attributes = signal<ProductAttribute[] | null>(null);
  protected readonly loadError = signal(false);
  protected readonly busy = signal<string | null>(null);
  protected readonly message = signal<{ text: string; error: boolean } | null>(null);
  /** null: closed; 'new': creating; otherwise the attribute being edited. */
  protected readonly editing = signal<string | null>(null);
  protected readonly formError = signal<string | null>(null);
  protected readonly newValues = signal<Record<string, string>>({});

  protected readonly form = this.fb.group({
    attributeName: ['', [Validators.required, Validators.maxLength(100)]],
    dataType: ['list' as 'list' | 'text', Validators.required],
    description: ['', Validators.maxLength(500)],
    isVariantDimension: [false],
    displayOrder: [0, [Validators.min(0), Validators.max(9999)]],
    values: [''],
  });

  ngOnInit(): void {
    this.load();
  }

  protected load(): void {
    this.loadError.set(false);
    this.service.list(true).subscribe({ next: (list) => this.attributes.set(list), error: () => this.loadError.set(true) });
  }

  protected error(path: string, label: string): string | null {
    return errorMessage(this.form.get(path), label);
  }

  protected startCreate(): void {
    this.form.reset({ dataType: 'list', displayOrder: 0, isVariantDimension: false });
    this.form.controls.dataType.enable();
    this.formError.set(null);
    this.editing.set('new');
  }

  protected startEdit(a: ProductAttribute): void {
    this.form.reset({ attributeName: a.attributeName, dataType: a.dataType, description: a.description ?? '', isVariantDimension: a.isVariantDimension, displayOrder: a.displayOrder, values: '' });
    this.formError.set(null);
    this.editing.set(a.productAttributeId);
  }

  protected save(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const v = this.form.getRawValue();
    const input = {
      attributeName: v.attributeName.trim(),
      dataType: v.dataType,
      description: v.description.trim() || null,
      isVariantDimension: v.isVariantDimension,
      displayOrder: Number(v.displayOrder) || 0,
      values: v.dataType === 'list' ? v.values.split(',').map((x) => x.trim()).filter((x) => x) : [],
    };
    const editing = this.editing();
    const request = editing === 'new' ? this.service.create(input) : this.service.update(editing!, input);
    this.busy.set('form');
    request.subscribe({
      next: () => {
        this.busy.set(null);
        this.editing.set(null);
        this.message.set({ text: 'Attribute saved.', error: false });
        this.load();
      },
      error: (error) => {
        this.busy.set(null);
        this.formError.set(applyServerErrors(this.form, error));
        if (error?.status === 409) this.formError.set(problemDetail(error));
      },
    });
  }

  protected toggleActive(a: ProductAttribute): void {
    this.run(a.productAttributeId, this.service.setActivation(a.productAttributeId, !a.isActive), a.isActive ? `"${a.attributeName}" deactivated.` : `"${a.attributeName}" activated.`);
  }

  protected remove(a: ProductAttribute): void {
    if (!confirm(`Delete the attribute "${a.attributeName}" and its values?`)) return;
    this.run(a.productAttributeId, this.service.delete(a.productAttributeId), `"${a.attributeName}" deleted.`);
  }

  protected setNewValue(attributeId: string, value: string): void {
    this.newValues.update((all) => ({ ...all, [attributeId]: value }));
  }

  protected addValue(a: ProductAttribute): void {
    const value = (this.newValues()[a.productAttributeId] ?? '').trim();
    if (!value) return;
    const order = (a.values.at(-1)?.displayOrder ?? 0) + 10;
    this.run(a.productAttributeId, this.service.addValue(a.productAttributeId, value, order), `Added "${value}".`, () => this.setNewValue(a.productAttributeId, ''));
  }

  protected renameValue(a: ProductAttribute, v: AttributeValue): void {
    const value = prompt(`Rename "${v.value}" to:`, v.value)?.trim();
    if (!value || value === v.value) return;
    this.run(a.productAttributeId, this.service.updateValue(a.productAttributeId, v.productAttributeValueId, value, v.displayOrder, v.isActive), 'Value renamed.');
  }

  protected toggleValue(a: ProductAttribute, v: AttributeValue): void {
    this.run(a.productAttributeId, this.service.updateValue(a.productAttributeId, v.productAttributeValueId, v.value, v.displayOrder, !v.isActive), v.isActive ? `"${v.value}" deactivated.` : `"${v.value}" activated.`);
  }

  protected deleteValue(a: ProductAttribute, v: AttributeValue): void {
    if (!confirm(`Delete the value "${v.value}"?`)) return;
    this.run(a.productAttributeId, this.service.deleteValue(a.productAttributeId, v.productAttributeValueId), `"${v.value}" deleted.`);
  }

  private run(id: string, request: Observable<unknown>, done: string, after?: () => void): void {
    this.busy.set(id);
    this.message.set(null);
    request.subscribe({
      next: () => {
        this.busy.set(null);
        this.message.set({ text: done, error: false });
        after?.();
        this.load();
      },
      error: (error) => {
        this.busy.set(null);
        this.message.set({ text: problemDetail(error), error: true });
      },
    });
  }
}
