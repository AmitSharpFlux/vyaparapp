import { Component, effect, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { datePresets } from '../reports.models';

export interface PeriodSelection {
  preset: string;
  from?: string;
  to?: string;
}

/** Date preset picker with a custom range. Dates are the shop's calendar dates; the API resolves the presets. */
@Component({
  selector: 'app-period-filter',
  imports: [FormsModule],
  template: `
    <div class="period">
      <label class="ui-field">
        <span>Period</span>
        <select [ngModel]="preset()" (ngModelChange)="choose($event)" name="period-preset">
          @if (allowAll()) { <option value="all">All time</option> }
          @for (option of presets; track option.value) {
            <option [value]="option.value">{{ option.label }}</option>
          }
        </select>
      </label>
      @if (preset() === 'custom') {
        <label class="ui-field"><span>From</span><input type="date" [(ngModel)]="from" name="period-from" /></label>
        <label class="ui-field"><span>To</span><input type="date" [(ngModel)]="to" name="period-to" /></label>
        <button class="ui-btn ui-btn-secondary" type="button" (click)="applyCustom()" [disabled]="!from || !to || from > to">Apply</button>
      }
    </div>
  `,
  styles: [`
    .period { display: flex; flex-wrap: wrap; gap: 10px; align-items: end; }
    .period .ui-field { flex: 0 1 170px; margin: 0; }
  `],
})
export class PeriodFilterComponent {
  readonly selection = input.required<PeriodSelection>();
  readonly allowAll = input(false);
  readonly changed = output<PeriodSelection>();

  protected readonly presets = datePresets;
  protected readonly preset = signal('this_month');
  protected from = '';
  protected to = '';

  constructor() {
    effect(() => {
      const value = this.selection();
      this.preset.set(value.preset);
      this.from = value.from ?? '';
      this.to = value.to ?? '';
    });
  }

  protected choose(value: string): void {
    this.preset.set(value);
    if (value !== 'custom') this.changed.emit({ preset: value });
  }

  protected applyCustom(): void {
    if (this.from && this.to && this.from <= this.to) this.changed.emit({ preset: 'custom', from: this.from, to: this.to });
  }
}
