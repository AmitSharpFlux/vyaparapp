import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { applyServerErrors, errorMessage, problemDetail } from '../../../shared/validation/form-validators';
import { formatQuantity, MeasurementUnit, SkuPermissions, UNIT_CATEGORIES, UnitCategory, UnitConversion } from '../product-sku.models';
import { UnitService } from '../unit.service';

const FACTOR = /^\d+(\.\d{1,10})?$/;

/** Units by category, the business's own units, conversions between units of one category, and a converter. */
@Component({
  selector: 'app-unit-management',
  imports: [ReactiveFormsModule, RouterLink],
  templateUrl: './unit-management.component.html',
})
export class UnitManagementComponent implements OnInit {
  private readonly service = inject(UnitService);
  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly canManage = computed(() => inject(AuthenticationService).hasPermission(SkuPermissions.manageUnits));

  protected readonly categories = UNIT_CATEGORIES;
  protected readonly format = formatQuantity;
  protected readonly units = signal<MeasurementUnit[] | null>(null);
  protected readonly conversions = signal<UnitConversion[]>([]);
  protected readonly message = signal<{ text: string; error: boolean } | null>(null);
  protected readonly busy = signal(false);
  protected readonly showUnitForm = signal(false);
  protected readonly unitFormError = signal<string | null>(null);
  protected readonly conversionError = signal<string | null>(null);
  protected readonly conversionResult = signal<string | null>(null);

  protected readonly unitForm = this.fb.group({
    unitName: ['', [Validators.required, Validators.maxLength(50)]],
    unitCode: ['', [Validators.required, Validators.pattern(/^[A-Za-z][A-Za-z0-9_]{0,19}$/)]],
    symbol: ['', [Validators.required, Validators.maxLength(20)]],
    unitCategory: ['count' as UnitCategory],
    allowsDecimal: [false],
    displayOrder: [0],
  });

  protected readonly conversionForm = this.fb.group({
    fromUnitId: ['', Validators.required],
    factor: ['', [Validators.required, Validators.pattern(FACTOR)]],
    toUnitId: ['', Validators.required],
  });

  protected readonly converterForm = this.fb.group({ quantity: ['1', Validators.pattern(/^\d+(\.\d+)?$/)], fromUnitId: [''], toUnitId: [''] });

  ngOnInit(): void {
    this.load();
  }

  protected load(): void {
    this.service.list(true).subscribe({ next: (u) => this.units.set(u), error: () => this.units.set([]) });
    this.service.conversions().subscribe({ next: (c) => this.conversions.set(c) });
  }

  protected unitsIn(category: string): MeasurementUnit[] {
    return (this.units() ?? []).filter((u) => u.unitCategory === category);
  }

  protected conversionsIn(category: string): UnitConversion[] {
    return this.conversions().filter((c) => c.unitCategory === category);
  }

  /** The "to" choices: active units of the same category as the "from" unit, so cross-category conversions cannot be built. */
  protected compatibleWith(unitId: string): MeasurementUnit[] {
    const from = (this.units() ?? []).find((u) => u.measurementUnitId === unitId);
    return (this.units() ?? []).filter((u) => from && u.isActive && u.unitCategory === from.unitCategory && u.measurementUnitId !== unitId);
  }

  protected error(path: string, label: string): string | null {
    const control = this.unitForm.get(path);
    if (control?.hasError('pattern') && (control.touched || control.dirty)) return 'Use letters, digits or _ starting with a letter.';
    return errorMessage(control, label);
  }

  protected saveUnit(): void {
    this.unitFormError.set(null);
    if (this.unitForm.invalid) {
      this.unitForm.markAllAsTouched();
      return;
    }
    const v = this.unitForm.getRawValue();
    this.busy.set(true);
    this.service.create({ ...v, unitCode: v.unitCode.trim().toLowerCase(), unitName: v.unitName.trim(), symbol: v.symbol.trim(), displayOrder: Number(v.displayOrder) || 0 }).subscribe({
      next: (unit) => {
        this.busy.set(false);
        this.showUnitForm.set(false);
        this.message.set({ text: `Added ${unit.unitName}. Add a conversion if it equals a number of other units.`, error: false });
        this.load();
      },
      error: (error) => {
        this.busy.set(false);
        this.unitFormError.set(applyServerErrors(this.unitForm, error));
      },
    });
  }

  protected toggleUnit(u: MeasurementUnit): void {
    this.run(this.service.setActivation(u.measurementUnitId, !u.isActive), u.isActive ? `${u.unitName} deactivated.` : `${u.unitName} activated.`);
  }

  protected addConversion(): void {
    this.conversionError.set(null);
    if (this.conversionForm.invalid) {
      this.conversionForm.markAllAsTouched();
      this.conversionError.set('Choose two units of the same kind and a factor greater than zero (up to 10 decimals).');
      return;
    }
    const v = this.conversionForm.getRawValue();
    if (Number(v.factor) <= 0) {
      this.conversionError.set('The factor must be greater than zero.');
      return;
    }
    this.busy.set(true);
    this.service.addConversion(v.fromUnitId, v.toUnitId, Number(v.factor)).subscribe({
      next: (c) => {
        this.busy.set(false);
        this.conversionForm.reset();
        this.message.set({ text: `Added ${c.description}.`, error: false });
        this.load();
      },
      error: (error) => {
        this.busy.set(false);
        this.conversionError.set(problemDetail(error));
      },
    });
  }

  protected deleteConversion(c: UnitConversion): void {
    if (!confirm(`Delete the conversion ${c.description}?`)) return;
    this.run(this.service.deleteConversion(c.unitConversionId), 'Conversion deleted.');
  }

  protected convert(): void {
    const v = this.converterForm.getRawValue();
    this.conversionResult.set(null);
    if (!v.fromUnitId || !v.toUnitId || !Number(v.quantity)) return;
    this.service.convert(Number(v.quantity), v.fromUnitId, v.toUnitId).subscribe({
      next: (r) => this.conversionResult.set(`${formatQuantity(r.quantity)} ${r.fromUnit.symbol} = ${formatQuantity(r.convertedQuantity)} ${r.toUnit.symbol}`),
      error: (error) => this.conversionResult.set(problemDetail(error, 'These units cannot be converted.')),
    });
  }

  private run(request: Observable<unknown>, done: string): void {
    this.busy.set(true);
    request.subscribe({
      next: () => {
        this.busy.set(false);
        this.message.set({ text: done, error: false });
        this.load();
      },
      error: (error) => {
        this.busy.set(false);
        this.message.set({ text: problemDetail(error), error: true });
      },
    });
  }
}
