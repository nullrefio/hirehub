import { ValidatorFn, Validators } from '@angular/forms';

/** Mirrors the server's PasswordPolicy (Nullref.HireHub.Infrastructure): 10-200 characters with at least one letter and one number. */
export const PASSWORD_MIN_LENGTH = 10;
export const PASSWORD_MAX_LENGTH = 200;
export const PASSWORD_HINT = 'At least 10 characters, with a letter and a number';

const letterAndDigit: ValidatorFn = (control) => {
  const value = String(control.value ?? '');
  if (value === '') return null;
  return /\p{L}/u.test(value) && /\p{N}/u.test(value) ? null : { letterAndDigit: true };
};

export const passwordPolicyValidators: ValidatorFn[] = [
  Validators.required,
  Validators.minLength(PASSWORD_MIN_LENGTH),
  Validators.maxLength(PASSWORD_MAX_LENGTH),
  letterAndDigit,
];
