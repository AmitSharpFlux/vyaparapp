import { FormControl, FormGroup } from '@angular/forms';
import { isValidGstin, gstinValidator, mobileValidator, panMatchesGstinValidator, panValidator, pinCodeValidator } from './shop-validators';

describe('shop validators', () => {
  it('validates GSTIN structure and check character like the API', () => {
    expect(isValidGstin('27AAPFU0939F1ZV')).toBe(true);
    expect(isValidGstin('27AAPFU0939F1ZA')).toBe(false);
    expect(isValidGstin('00AAPFU0939F1ZV')).toBe(false);
    expect(isValidGstin('27AAPFU0939F1Y5')).toBe(false);
  });

  it('treats GSTIN and PAN as optional but validates them when present', () => {
    expect(gstinValidator(new FormControl(''))).toBeNull();
    expect(gstinValidator(new FormControl('27aapfu0939f1zv'))).toBeNull();
    expect(gstinValidator(new FormControl('BAD'))).toEqual({ gstin: true });
    expect(panValidator(new FormControl('abcde1234f'))).toBeNull();
    expect(panValidator(new FormControl('ABCD1234F'))).toEqual({ pan: true });
  });

  it('applies Indian mobile and PIN rules only when the country is India', () => {
    const form = new FormGroup({
      country: new FormControl('India'),
      mobileNumber: new FormControl('+91 98765-43210', mobileValidator),
      pinCode: new FormControl('411001', pinCodeValidator),
    });
    expect(form.valid).toBe(true);

    form.controls.mobileNumber.setValue('+971501234567');
    form.controls.pinCode.setValue('00000');
    expect(form.controls.mobileNumber.errors).toEqual({ mobile: true });
    expect(form.controls.pinCode.errors).toEqual({ pinCode: true });

    form.controls.country.setValue('United Arab Emirates');
    form.controls.mobileNumber.updateValueAndValidity();
    form.controls.pinCode.updateValueAndValidity();
    expect(form.valid).toBe(true);
  });

  it('flags a PAN that does not match the GSTIN', () => {
    const form = new FormGroup(
      { gstin: new FormControl('27AAPFU0939F1ZV'), panNumber: new FormControl('ABCDE1234F') },
      { validators: panMatchesGstinValidator },
    );
    expect(form.errors).toEqual({ panMismatch: true });
    form.controls.panNumber.setValue('aapfu0939f');
    expect(form.errors).toBeNull();
  });
});
