import { AbstractControl, ValidationErrors } from '@angular/forms';

/** A positive amount with at most two decimal places (paise), matching the API's money rules. */
export function moneyValidator(control: AbstractControl): ValidationErrors | null {
  const raw = control.value;
  if (raw === null || raw === undefined || raw === '') return null;
  const value = Number(raw);
  if (!Number.isFinite(value) || value <= 0) return { money: 'positive' };
  return Math.abs(Math.round(value * 100) - value * 100) > 1e-6 ? { money: 'precision' } : null;
}

/** Sums money values in paise to avoid floating-point drift (0.1 + 0.2). */
export function sumMoney(values: readonly number[]): number {
  return values.reduce((total, value) => total + Math.round(Number(value || 0) * 100), 0) / 100;
}

/** Today's date in the browser's time zone as yyyy-MM-dd. */
export function todayIso(now: Date = new Date()): string {
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`;
}
