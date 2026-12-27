import { extractServerErrorMessage } from './http-error';

describe('extractServerErrorMessage', () => {
  const fb = 'fallback';

  it('falls back when there is no body', () => {
    expect(extractServerErrorMessage(null, fb)).toBe(fb);
    expect(extractServerErrorMessage({}, fb)).toBe(fb);
    expect(extractServerErrorMessage({ error: null }, fb)).toBe(fb);
  });

  it('reads a plain string body', () => {
    expect(extractServerErrorMessage({ error: 'boom' }, fb)).toBe('boom');
  });

  it('reads a flat message', () => {
    expect(extractServerErrorMessage({ error: { message: 'bad' } }, fb)).toBe('bad');
  });

  it('reads ProblemDetails detail before title', () => {
    const err = { error: { title: 'Unprocessable Entity', detail: 'Needs 2 scorecards first.' } };
    expect(extractServerErrorMessage(err, fb)).toBe('Needs 2 scorecards first.');
  });

  it('reads a bare { error } body', () => {
    expect(extractServerErrorMessage({ error: { error: 'Expiry must be in the future.' } }, fb)).toBe(
      'Expiry must be in the future.',
    );
  });

  it('reads an errors dictionary of strings and { message } objects', () => {
    const err = { error: { errors: { name: ['Name is required'], expiresAt: [{ message: 'Too soon' }] } } };
    expect(extractServerErrorMessage(err, fb)).toBe('Name is required Too soon');
  });

  it('falls back to title, then the fallback', () => {
    expect(extractServerErrorMessage({ error: { title: 'One or more validation errors' } }, fb)).toBe(
      'One or more validation errors',
    );
    expect(extractServerErrorMessage({ error: { error: '  ' } }, fb)).toBe(fb);
  });
});
