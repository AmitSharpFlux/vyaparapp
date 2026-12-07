import { DecimalPipe } from '@angular/common';
import { Component, effect, inject, input, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { catchError, of, switchMap } from 'rxjs';
import { errorMessage, problemDetail } from '../../../shared/validation/form-validators';
import { ProductSku } from '../../products/product-sku.models';
import { SkuPickerComponent } from '../../products/sku-picker/sku-picker.component';
import { GstPageContext } from '../gst-page-context.service';
import { GstCalculation, todayIso } from '../gst.models';
import { GstService } from '../gst.service';

@Component({
  selector: 'app-gst-preview',
  imports: [DecimalPipe, ReactiveFormsModule, RouterLink, SkuPickerComponent],
  templateUrl: './gst-preview.component.html',
})
export class GstPreviewComponent {
  readonly shopId = input.required<string>();
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly context = inject(GstPageContext);
  private readonly gst = inject(GstService);
  protected readonly shop = toSignal(toObservable(this.shopId).pipe(switchMap((id) => this.context.shop(id)), catchError(() => of(null))));
  protected readonly result = signal<GstCalculation | null>(null);
  protected readonly calculating = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly form = this.fb.group({
    placeOfSupplyState: ['', Validators.required],
    asOfDate: [todayIso(), Validators.required],
    lines: this.fb.array([this.createLine()]),
  });

  protected fieldError(path: string, label: string): string | null {
    return errorMessage(this.form.get(path), label);
  }

  constructor() {
    effect(() => {
      const state = this.shop()?.state;
      if (state && !this.form.controls.placeOfSupplyState.value) {
        this.form.controls.placeOfSupplyState.setValue(state);
      }
    });
  }

  protected get lines() {
    return this.form.controls.lines;
  }

  protected addLine(): void {
    this.lines.push(this.createLine());
    this.result.set(null);
  }

  protected removeLine(index: number): void {
    if (this.lines.length > 1) this.lines.removeAt(index);
    this.result.set(null);
  }

  protected selectSku(index: number, sku: ProductSku): void {
    this.lines.at(index).patchValue({ productSkuId: sku.productSkuId, displayName: sku.displayName });
    this.result.set(null);
  }

  protected calculate(): void {
    const shop = this.shop();
    this.form.markAllAsTouched();
    if (!shop || this.form.invalid) return;
    const value = this.form.getRawValue();
    if (value.lines.some((line) => !line.productSkuId)) {
      this.error.set('Select a SKU for every line.');
      return;
    }

    this.calculating.set(true);
    this.error.set(null);
    this.result.set(null);
    this.gst.calculate(shop.shopId, {
      placeOfSupplyState: value.placeOfSupplyState.trim(),
      asOfDate: value.asOfDate || null,
      lines: value.lines.map((line) => ({
        productSkuId: line.productSkuId,
        quantity: Number(line.quantity),
        unitPrice: Number(line.unitPrice),
      })),
    }).subscribe({
      next: (result) => {
        this.calculating.set(false);
        this.result.set(result);
      },
      error: (error) => {
        this.calculating.set(false);
        this.error.set(problemDetail(error));
      },
    });
  }

  private createLine() {
    return this.fb.group({
      productSkuId: [''],
      displayName: [''],
      quantity: [1, [Validators.required, Validators.min(0.0001), Validators.max(999999999999)]],
      unitPrice: [0, [Validators.required, Validators.min(0), Validators.max(999999999999)]],
    });
  }
}
