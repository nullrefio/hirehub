import { kioskLink, readKioskToken } from './kiosk-link';

describe('kiosk link', () => {
  it('builds the link with the token in the fragment, never in the query string', () => {
    const link = kioskLink('https://app.hirehub.cc/', 'acme staffing', 'Ab-_9');
    expect(link).toBe('https://app.hirehub.cc/wallboard/acme%20staffing#k=Ab-_9');
    expect(link).not.toContain('?');
  });

  it('reads the token back from the fragment', () => {
    expect(readKioskToken('k=Ab-_9')).toBe('Ab-_9');
    expect(readKioskToken(new URL(kioskLink('https://x.io', 'acme', 'tok/en+1')).hash.slice(1))).toBe('tok/en+1');
  });

  it('answers null for a missing or empty token', () => {
    expect(readKioskToken(null)).toBeNull();
    expect(readKioskToken(undefined)).toBeNull();
    expect(readKioskToken('')).toBeNull();
    expect(readKioskToken('k=')).toBeNull();
    expect(readKioskToken('other=1')).toBeNull();
  });
});
