import { HttpErrorResponse } from '@angular/common/http';
import { AbstractControl, FormGroup, ValidationErrors, ValidatorFn } from '@angular/forms';

const GSTIN_CHARACTERS = '0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ';
const GSTIN_PATTERN = /^[0-9]{2}[A-Z]{5}[0-9]{4}[A-Z][1-9A-Z]Z[0-9A-Z]$/;
const PAN_PATTERN = /^[A-Z]{5}[0-9]{4}[A-Z]$/;

export function isIndia(country: string | null | undefined): boolean {
  const value = (country ?? '').trim().toLowerCase();
  return value === 'india' || value === 'in';
}

/** GSTIN structure, state code and check character (same rules as the API). */
export function isValidGstin(value: string): boolean {
  if (!GSTIN_PATTERN.test(value)) return false;
  const state = Number(value.slice(0, 2));
  if ((state < 1 || state > 38) && state !== 97 && state !== 99) return false;
  let sum = 0;
  for (let i = 0; i < 14; i++) {
    const product = GSTIN_CHARACTERS.indexOf(value[i]) * (i % 2 === 0 ? 1 : 2);
    sum += Math.floor(product / 36) + (product % 36);
  }
  return GSTIN_CHARACTERS[(36 - (sum % 36)) % 36] === value[14];
}

const optional = (test: (value: string) => boolean, error: string): ValidatorFn => (control) => {
  const value = String(control.value ?? '').trim().toUpperCase();
  return !value || test(value) ? null : { [error]: true };
};

export const gstinValidator = optional(isValidGstin, 'gstin');
export const panValidator = optional((value) => PAN_PATTERN.test(value), 'pan');

/** Mobile number: Indian 10-digit (optional +91/0) for India, international E.164 otherwise. */
export const mobileValidator: ValidatorFn = (control) => {
  const value = String(control.value ?? '').replace(/[\s\-()]/g, '');
  if (!value) return null;
  const indian = /^(?:\+91|91|0)?[6-9][0-9]{9}$/.test(value);
  const valid = indian || (!isIndia(control.parent?.get('country')?.value) && /^\+[1-9][0-9]{7,14}$/.test(value));
  return valid ? null : { mobile: true };
};

/** PIN code: 6 digits for India, a generic 3–10 character postal code elsewhere. */
export const pinCodeValidator: ValidatorFn = (control) => {
  const value = String(control.value ?? '').trim().toUpperCase();
  if (!value) return null;
  const pattern = isIndia(control.parent?.get('country')?.value) ? /^[1-9][0-9]{5}$/ : /^[A-Z0-9][A-Z0-9 -]{1,8}[A-Z0-9]$/;
  return pattern.test(value) ? null : { pinCode: true };
};

/** Money amounts: at most two decimal places. */
export const twoDecimalsValidator: ValidatorFn = (control) => {
  const value = control.value;
  if (value === null || value === undefined || value === '') return null;
  return /^-?\d+(\.\d{1,2})?$/.test(String(value)) ? null : { decimals: true };
};

/** When both are present, the PAN must equal characters 3–12 of the GSTIN. */
export const panMatchesGstinValidator: ValidatorFn = (group: AbstractControl): ValidationErrors | null => {
  const gstin = String(group.get('gstin')?.value ?? '').trim().toUpperCase();
  const pan = String(group.get('panNumber')?.value ?? '').trim().toUpperCase();
  return gstin && pan && isValidGstin(gstin) && gstin.slice(2, 12) !== pan ? { panMismatch: true } : null;
};

/** Applies ASP.NET validation-problem field errors (e.g. "Gstin", "Tax.BusinessGstin") to matching controls. */
export function applyServerErrors(form: FormGroup, error: unknown): string {
  if (!(error instanceof HttpErrorResponse)) return 'Something went wrong. Please try again.';
  const problem = error.error as { detail?: string; title?: string; errors?: Record<string, string[]> } | null;
  for (const [key, messages] of Object.entries(problem?.errors ?? {})) {
    const path = key.split('.').map((part) => part.charAt(0).toLowerCase() + part.slice(1)).join('.');
    const control = form.get(path);
    if (control) {
      control.setErrors({ ...(control.errors ?? {}), server: messages[0] });
      control.markAsTouched();
    }
  }
  if (error.status === 0) return 'The server could not be reached.';
  if (error.status === 403) return problem?.detail ?? 'You do not have permission to do this.';
  return problem?.errors ? 'Please correct the highlighted fields.' : (problem?.detail ?? 'The request could not be completed.');
}

/** Human-readable message for the first error on a control. */
export function errorMessage(control: AbstractControl | null, label: string): string | null {
  if (!control || !control.errors || !(control.touched || control.dirty)) return null;
  const errors = control.errors;
  if (errors['server']) return errors['server'];
  if (errors['required']) return `${label} is required.`;
  if (errors['email']) return 'Enter a valid email address.';
  if (errors['maxlength']) return `${label} must be at most ${errors['maxlength'].requiredLength} characters.`;
  if (errors['min'] || errors['max']) return `${label} is out of range.`;
  if (errors['gstin']) return 'Enter a valid 15-character GSTIN.';
  if (errors['pan']) return 'Enter a valid PAN (e.g. ABCDE1234F).';
  if (errors['mobile']) return 'Enter a valid mobile number.';
  if (errors['pinCode']) return 'Enter a valid PIN code.';
  if (errors['decimals']) return `${label} can have at most 2 decimal places.`;
  if (errors['pattern']) return `${label} contains invalid characters.`;
  return `${label} is invalid.`;
}

/** Message for a failed action outside a form (delete, activation…): the API's detail, or a generic fallback. */
export function problemDetail(error: unknown, fallback = 'The change could not be saved.'): string {
  if (!(error instanceof HttpErrorResponse)) return fallback;
  if (error.status === 0) return 'The server could not be reached.';
  if (error.status === 403) return 'You do not have permission to do this.';
  const problem = error.error as { detail?: string; errors?: Record<string, string[]> } | null;
  const first = problem?.errors ? Object.values(problem.errors)[0]?.[0] : null;
  return first ?? problem?.detail ?? fallback;
}
