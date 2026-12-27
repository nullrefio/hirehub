import { environment } from '../../../environments/environment';
import { isApiArea } from './api-path';

describe('isApiArea', () => {
  const base = environment.apiBaseUrl;

  it('matches the area root and anything below it', () => {
    expect(isApiArea(`${base}/candidate`, 'candidate')).toBe(true);
    expect(isApiArea(`${base}/candidate/me`, 'candidate')).toBe(true);
    expect(isApiArea(`${base}/candidate/applications?x=1`, 'candidate')).toBe(true);
    expect(isApiArea(`${base}/public/acme/company`, 'public')).toBe(true);
  });

  it('does not match sibling areas, query strings or other hosts', () => {
    expect(isApiArea(`${base}/candidates`, 'candidate')).toBe(false);
    expect(isApiArea(`${base}/candidates/candidate/1`, 'candidate')).toBe(false);
    expect(isApiArea(`${base}/users?next=/candidate/me`, 'candidate')).toBe(false);
    expect(isApiArea(`${base}/users#/public/x`, 'public')).toBe(false);
    expect(isApiArea('https://evil.example/api/v1/candidate/me', 'candidate')).toBe(false);
    expect(isApiArea('/x', 'candidate')).toBe(false);
  });
});
